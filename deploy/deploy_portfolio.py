import os
import sys
import time
import paramiko

HOST = "87.106.150.255"
USER = "root"
PASSWORD = os.environ["VPS_PASSWORD"]
LOCAL_DIR = r"C:\Users\madhu\Downloads\Midhun_Madhu_Portfolio (1)\midhun-portfolio"
REMOTE_DIR = "/var/www/midhun.info"
SITE_FILES = ("index.html", "styles.css", "script.js", "cv.pdf", "favicon.svg")
NGINX_LOCAL = os.path.join(os.path.dirname(__file__), "nginx-midhun.info.conf")
NGINX_AVAILABLE = "/etc/nginx/sites-available/midhun.info"
NGINX_ENABLED = "/etc/nginx/sites-enabled/midhun.info"


def run(ssh, cmd, check=True):
    print(f"$ {cmd}")
    _, stdout, stderr = ssh.exec_command(cmd, get_pty=True)
    out = stdout.read().decode(errors="replace")
    err = stderr.read().decode(errors="replace")
    code = stdout.channel.recv_exit_status()
    if out.strip():
        print(out.strip()[-2000:].encode("ascii", errors="replace").decode("ascii"))
    if code != 0 and check:
        if err.strip():
            print(err.strip()[-1000:].encode("ascii", errors="replace").decode("ascii"))
        raise RuntimeError(f"Command failed ({code}): {cmd}")
    return out, err, code


def main():
    missing = [name for name in SITE_FILES if not os.path.isfile(os.path.join(LOCAL_DIR, name))]
    if missing:
        raise FileNotFoundError(f"Missing site files: {', '.join(missing)}")
    if not os.path.isfile(NGINX_LOCAL):
        raise FileNotFoundError(NGINX_LOCAL)

    ssh = paramiko.SSHClient()
    ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
    print(f"Connecting to {HOST}...")
    ssh.connect(HOST, username=USER, password=PASSWORD, timeout=30)

    run(ssh, f"mkdir -p {REMOTE_DIR}")
    run(ssh, "id www-data || useradd -r -s /usr/sbin/nologin www-data", check=False)

    print("Uploading site files...")
    sftp = ssh.open_sftp()
    for name in SITE_FILES:
        sftp.put(os.path.join(LOCAL_DIR, name), f"{REMOTE_DIR}/{name}")
    sftp.put(NGINX_LOCAL, NGINX_AVAILABLE)
    sftp.close()

    run(ssh, f"chown -R www-data:www-data {REMOTE_DIR}")
    run(ssh, f"find {REMOTE_DIR} -type d -exec chmod 755 {{}} +")
    run(ssh, f"find {REMOTE_DIR} -type f -exec chmod 644 {{}} +")
    run(ssh, f"ln -sfn {NGINX_AVAILABLE} {NGINX_ENABLED}")
    run(ssh, "nginx -t")
    run(ssh, "systemctl reload nginx")
    time.sleep(1)

    code_out, _, _ = run(
        ssh,
        "curl -sI -H 'Host: midhun.info' http://127.0.0.1/ | head -n 1",
        check=False,
    )
    print(f"Local Host midhun.info: {code_out.strip()}")

    binta_out, _, _ = run(
        ssh,
        "curl -sI -H 'Host: binta.midhun.info' http://127.0.0.1/ | head -n 1",
        check=False,
    )
    print(f"Local Host binta.midhun.info: {binta_out.strip()}")

    ssh.close()
    print("Portfolio deploy complete.")


if __name__ == "__main__":
    try:
        main()
    except Exception as e:
        print(f"ERROR: {e}")
        sys.exit(1)
