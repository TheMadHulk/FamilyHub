import os
import paramiko

ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect("87.106.150.255", username="root", password=os.environ["VPS_PASSWORD"], timeout=30)


def run(cmd):
    _, o, _ = ssh.exec_command(cmd)
    return o.read().decode(errors="replace").strip()


checks = [
    ("ENV", "grep ASPNETCORE_ENVIRONMENT /etc/familyhub.env"),
    ("robots.txt", "curl -s https://binta.midhun.info/robots.txt | head -8"),
    ("X-Robots-Tag (browser)", 'curl -sI -A "Mozilla/5.0" https://binta.midhun.info/login'),
    ("GPTBot", 'curl -sI -A "GPTBot" https://binta.midhun.info/ | head -1'),
    ("Googlebot", 'curl -sI -A "Googlebot" https://binta.midhun.info/ | head -1'),
    ("meta robots", 'curl -s -A "Mozilla/5.0" https://binta.midhun.info/login | grep -i robots'),
]

for name, cmd in checks:
    print(f"=== {name} ===")
    print(run(cmd))
    print()

ssh.close()
