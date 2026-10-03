#!/usr/bin/env bash
# Utrditev čistega strežnika Rocky Linux 10 (Hetzner Cloud) za SignetMail. Zaženi kot root ENKRAT, po prvi prijavi:
#   sudo ./harden.sh <uporabnik> "<javni SSH ključ>"
# SSH (brez root in gesel) se utrdi šele na koncu, ko potrdiš, da prijava s ključem v drugem oknu deluje.
#
# Naredi:
#   1. uporabnik z ključem in sudo; na koncu (po potrditvi) prijava root in z geslom izklopljena
#   2. požarni zid (firewalld): samo 22 (z omejitvijo hitrosti), 80, 443
#   3. fail2ban za SSH
#   4. samodejne varnostne posodobitve (dnf-automatic)
#   5. SELinux v načinu enforcing (preveri)
#   6. Docker z varnejšimi privzetki
#   7. jedro: sysctl utrditev
set -euo pipefail

[ "$(id -u)" = 0 ] || { echo "Zaženi kot root (sudo)."; exit 1; }
USER_NAME=${1:?Uporaba: harden.sh <uporabnik> "<javni ključ>"}
PUBKEY=${2:?Manjka javni SSH ključ (ssh-ed25519 AAAA… ali ssh-rsa …)}
case "$PUBKEY" in ssh-ed25519\ *|ssh-rsa\ *|ecdsa-sha2-*) ;; *) echo "To ni javni SSH ključ."; exit 1;; esac

echo "== 1. Uporabnik in SSH =="
id "$USER_NAME" >/dev/null 2>&1 || useradd -m -G wheel "$USER_NAME"
install -d -m 700 -o "$USER_NAME" -g "$USER_NAME" "/home/$USER_NAME/.ssh"
grep -qxF "$PUBKEY" "/home/$USER_NAME/.ssh/authorized_keys" 2>/dev/null || echo "$PUBKEY" >> "/home/$USER_NAME/.ssh/authorized_keys"
chown "$USER_NAME:$USER_NAME" "/home/$USER_NAME/.ssh/authorized_keys"
chmod 600 "/home/$USER_NAME/.ssh/authorized_keys"
# sudo samo s ključem prijavljen uporabnik: geslo ni potrebno (račun nima gesla)
echo "$USER_NAME ALL=(ALL) NOPASSWD:ALL" > "/etc/sudoers.d/90-$USER_NAME"
chmod 440 "/etc/sudoers.d/90-$USER_NAME"


echo "== 2. Požarni zid =="
dnf -y install firewalld >/dev/null
systemctl enable --now firewalld
firewall-cmd --permanent --remove-service=cockpit 2>/dev/null || true
firewall-cmd --permanent --remove-service=dhcpv6-client 2>/dev/null || true
firewall-cmd --permanent --add-service=http --add-service=https
# SSH: največ 6 novih povezav na minuto
# Navadno pravilo za ssh odstranimo šele, ko je pravilo z omejitvijo uspešno dodano (sicer bi se zaklenili ven).
if firewall-cmd --permanent --add-rich-rule='rule service name="ssh" accept limit value="6/m"'; then
  firewall-cmd --permanent --remove-service=ssh || true
else
  firewall-cmd --permanent --add-service=ssh
fi
firewall-cmd --reload

echo "== 3. fail2ban =="
dnf -y install epel-release >/dev/null
dnf -y install fail2ban >/dev/null
cat > /etc/fail2ban/jail.d/signetmail.local <<'CONF'
[DEFAULT]
bantime  = 1h
findtime = 10m
maxretry = 4
backend  = systemd

[sshd]
enabled = true
CONF
systemctl enable --now fail2ban

echo "== 4. Samodejne varnostne posodobitve =="
dnf -y install dnf-automatic >/dev/null
sed -i 's/^upgrade_type.*/upgrade_type = security/; s/^apply_updates.*/apply_updates = yes/' /etc/dnf/automatic.conf
systemctl enable --now dnf-automatic.timer

echo "== 5. SELinux =="
if [ "$(getenforce)" != "Enforcing" ]; then
  sed -i 's/^SELINUX=.*/SELINUX=enforcing/' /etc/selinux/config
  echo "SELinux bo enforcing po ponovnem zagonu."
fi

echo "== 6. Docker =="
if ! command -v docker >/dev/null; then
  dnf -y install dnf-plugins-core >/dev/null
  dnf config-manager --add-repo https://download.docker.com/linux/rhel/docker-ce.repo
  dnf -y install docker-ce docker-ce-cli containerd.io docker-compose-plugin >/dev/null
fi
install -d /etc/docker
cat > /etc/docker/daemon.json <<'CONF'
{
  "no-new-privileges": true,
  "live-restore": true,
  "userland-proxy": false,
  "log-driver": "json-file",
  "log-opts": { "max-size": "10m", "max-file": "5" }
}
CONF
systemctl enable --now docker
# Uporabnik v skupini docker je enakovreden rootu; sudo docker je dovolj.

echo "== 7. Jedro =="
cat > /etc/sysctl.d/90-signetmail.conf <<'CONF'
net.ipv4.conf.all.rp_filter = 1
net.ipv4.conf.default.rp_filter = 1
net.ipv4.conf.all.accept_redirects = 0
net.ipv4.conf.default.accept_redirects = 0
net.ipv6.conf.all.accept_redirects = 0
net.ipv4.conf.all.send_redirects = 0
net.ipv4.conf.all.accept_source_route = 0
net.ipv4.icmp_echo_ignore_broadcasts = 1
net.ipv4.tcp_syncookies = 1
kernel.kptr_restrict = 2
kernel.dmesg_restrict = 1
kernel.yama.ptrace_scope = 1
fs.protected_hardlinks = 1
fs.protected_symlinks = 1
CONF
sysctl --system >/dev/null

echo "== 8. SSH: samo ključ, brez root =="
echo "V DRUGEM oknu preizkusi:  ssh $USER_NAME@<ip>   (prijava s ključem MORA delovati)."
read -r -p "Ali prijava s ključem deluje? Vpiši 'da' za utrditev SSH: " answer
if [ "$answer" = "da" ]; then
cat > /etc/ssh/sshd_config.d/10-signetmail-hardening.conf <<'CONF'
PermitRootLogin no
PasswordAuthentication no
KbdInteractiveAuthentication no
PubkeyAuthentication yes
AuthenticationMethods publickey
MaxAuthTries 3
LoginGraceTime 20
ClientAliveInterval 300
ClientAliveCountMax 2
X11Forwarding no
AllowTcpForwarding no
AllowAgentForwarding no
CONF
sshd -t

  systemctl reload sshd
  echo "SSH utrjen: root in gesla izklopljeni."
else
  echo "SSH NI spremenjen (root in geslo še delujeta). Ponovi skripto, ko ključ deluje."
fi

echo
echo "Končano. Naslednji koraki:"
echo "  1. Hetzner Cloud Firewall (konzola): dovoli samo 22 (tvoj IP), 80, 443 — dodatna plast pred strežnikom."
