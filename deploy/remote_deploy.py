import os
import sys
import time
import paramiko

HOST = "87.106.150.255"
USER = "root"
PASSWORD = os.environ["VPS_PASSWORD"]
LOCAL_PUBLISH = r"c:\Users\madhu\Fam Dash\publish"
REMOTE_DIR = "/var/www/familyhub"


def require_env(name: str) -> str:
    value = os.environ.get(name, "").strip()
    if not value:
        raise RuntimeError(f"Missing environment variable: {name}")
    return value


def build_env(vault_key: str) -> str:
    emails = [email.strip() for email in os.environ.get("AUTH_ALLOWED_EMAILS", "").split(",") if email.strip()]
    if not emails:
        raise RuntimeError("Missing environment variable: AUTH_ALLOWED_EMAILS")
    email_lines = "\n".join(f"Auth__AllowedEmails__{i}={email}" for i, email in enumerate(emails))
    database = os.environ.get("MONGODB_DATABASE_NAME", "familyhub").strip() or "familyhub"
    calendar_id = os.environ.get("GOOGLE_CALENDAR_ID", "primary").strip() or "primary"
    model = os.environ.get("OPENAI_MODEL", "gpt-4.1-nano").strip() or "gpt-4.1-nano"
    return f"""ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:5000

MongoDB__ConnectionString={require_env("MONGODB_CONNECTION_STRING")}
MongoDB__DatabaseName={database}

{email_lines}

Google__ClientId={require_env("GOOGLE_CLIENT_ID")}
Google__ClientSecret={require_env("GOOGLE_CLIENT_SECRET")}
Google__CalendarId={calendar_id}

OpenAI__ApiKey={require_env("OPENAI_API_KEY")}
OpenAI__Model={model}
Vault__EncryptionKey={vault_key}
Vault__PinSessionMinutes=15
"""

SYSTEMD = """[Unit]
Description=Family Hub (binta.midhun.info)
After=network.target

[Service]
WorkingDirectory=/var/www/familyhub
ExecStart=/usr/bin/dotnet /var/www/familyhub/FamilyHub.Web.dll
EnvironmentFile=/etc/familyhub.env
Restart=always
RestartSec=10
User=www-data

[Install]
WantedBy=multi-user.target
"""

NGINX = """server {
    listen 80;
    server_name binta.midhun.info;

    location / {
        proxy_pass http://127.0.0.1:5000;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_read_timeout 3600;
    }
}
"""


def run(ssh, cmd, check=True):
    print(f"$ {cmd[:120]}{'...' if len(cmd) > 120 else ''}")
    _, stdout, stderr = ssh.exec_command(cmd, get_pty=True)
    out = stdout.read().decode(errors="replace")
    err = stderr.read().decode(errors="replace")
    code = stdout.channel.recv_exit_status()
    if out.strip():
        print(out.strip()[-2000:].encode("ascii", errors="replace").decode("ascii"))
    if code != 0 and check:
        print(err.strip()[-1000:])
        raise RuntimeError(f"Command failed ({code}): {cmd}")
    return out, err, code


def upload_dir(sftp, local, remote):
    for root, dirs, files in os.walk(local):
        rel = os.path.relpath(root, local).replace("\\", "/")
        remote_root = remote if rel == "." else f"{remote}/{rel}"
        try:
            sftp.stat(remote_root)
        except FileNotFoundError:
            sftp.mkdir(remote_root)
        for f in files:
            lp = os.path.join(root, f)
            rp = f"{remote_root}/{f}"
            sftp.put(lp, rp)


def main():
    ssh = paramiko.SSHClient()
    ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
    print(f"Connecting to {HOST}...")
    ssh.connect(HOST, username=USER, password=PASSWORD, timeout=30)

    run(ssh, "export DEBIAN_FRONTEND=noninteractive && apt-get update -qq")
    run(ssh, "apt-get install -y -qq nginx certbot python3-certbot-nginx curl", check=False)

    # Install .NET 10 if missing
    _, _, code = run(ssh, "command -v dotnet", check=False)
    if "dotnet" not in _:
        run(ssh, "curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh")
        run(ssh, "bash /tmp/dotnet-install.sh --channel 10.0 --install-dir /usr/share/dotnet")
        run(ssh, "ln -sf /usr/share/dotnet/dotnet /usr/bin/dotnet")

    run(ssh, "dotnet --version")

    # Generate vault key and write env
    vault_key, _, _ = run(ssh, "openssl rand -base64 32 | tr -d '\\n'")
    vault_key = vault_key.strip().splitlines()[-1]
    env = build_env(vault_key)

    run(ssh, f"mkdir -p {REMOTE_DIR}")
    run(ssh, "id www-data || useradd -r -s /usr/sbin/nologin www-data", check=False)
    run(ssh, f"chown -R www-data:www-data {REMOTE_DIR}")

    sftp = ssh.open_sftp()
    with sftp.file("/etc/familyhub.env", "w") as f:
        f.write(env)
    run(ssh, "chmod 600 /etc/familyhub.env")

    with sftp.file("/etc/systemd/system/familyhub.service", "w") as f:
        f.write(SYSTEMD)
    with sftp.file("/etc/nginx/sites-available/familyhub", "w") as f:
        f.write(NGINX)

    print("Uploading app files...")
    upload_dir(sftp, LOCAL_PUBLISH, REMOTE_DIR)
    sftp.close()

    run(ssh, f"chown -R www-data:www-data {REMOTE_DIR}")
    run(ssh, "ln -sf /etc/nginx/sites-available/familyhub /etc/nginx/sites-enabled/familyhub")
    run(ssh, "rm -f /etc/nginx/sites-enabled/default", check=False)
    run(ssh, "nginx -t")
    run(ssh, "systemctl daemon-reload")
    run(ssh, "systemctl enable familyhub")
    run(ssh, "systemctl restart familyhub")
    run(ssh, "systemctl restart nginx")
    time.sleep(3)
    run(ssh, "systemctl is-active familyhub")
    run(ssh, "curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:5000/", check=False)

    print("Attempting SSL certificate...")
    _, _, cert_code = run(
        ssh,
        "certbot --nginx -d binta.midhun.info --non-interactive --agree-tos -m midhukklm@gmail.com --redirect",
        check=False,
    )

    run(ssh, "ufw allow OpenSSH", check=False)
    run(ssh, "ufw allow 'Nginx Full'", check=False)
    run(ssh, "ufw --force enable", check=False)

    ssh.close()
    print("DONE")
    return cert_code


if __name__ == "__main__":
    try:
        cert_code = main()
        sys.exit(0 if cert_code == 0 else 2)
    except Exception as e:
        print(f"ERROR: {e}")
        sys.exit(1)
