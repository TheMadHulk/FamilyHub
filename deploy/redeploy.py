import os
import sys
import time
import paramiko

HOST = "87.106.150.255"
USER = "root"
PASSWORD = os.environ["VPS_PASSWORD"]
LOCAL_PUBLISH = r"c:\Users\madhu\Fam Dash\publish"
REMOTE_DIR = "/var/www/familyhub"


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

    run(ssh, "systemctl stop familyhub", check=False)

    print("Uploading app files...")
    sftp = ssh.open_sftp()
    upload_dir(sftp, LOCAL_PUBLISH, REMOTE_DIR)
    sftp.close()

    run(ssh, f"chown -R www-data:www-data {REMOTE_DIR}")
    run(ssh, "systemctl start familyhub")
    time.sleep(3)
    run(ssh, "systemctl is-active familyhub")
    _, out, _ = run(ssh, "curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:5000/", check=False)
    print(f"HTTP status: {out.strip()}")

    ssh.close()
    print("Redeploy complete.")


if __name__ == "__main__":
    try:
        main()
    except Exception as e:
        print(f"ERROR: {e}")
        sys.exit(1)
