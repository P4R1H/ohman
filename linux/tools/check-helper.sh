#!/usr/bin/env bash
# Ohman: why can the window not reach ohman-helper? (#156, #158)
#   curl -fsSL https://raw.githubusercontent.com/P4R1H/ohman/main/linux/tools/check-helper.sh | bash
# What it does to the machine: nothing. It only reads: the service, its log, the group, the socket, SELinux, and
# Ohman's own install check. It writes ~/ohman-helper-check.txt with your user name, host name and home folder
# replaced. The parts that need root use "sudo -n": they run only if sudo needs no password right now (run
# "sudo -v" first to include them); otherwise they are skipped with a note.
set -u
SVC=ohman-helper.service
main() {
  local SUDO=""
  if [ "$(id -u)" != 0 ] && command -v sudo >/dev/null 2>&1 && sudo -n true 2>/dev/null; then SUDO=1; fi
  sec() { printf '\n== %s\n' "$*"; }
  run() { printf '$ %s\n' "$*"; timeout 60 "$@" 2>&1 | head -n 150; }
  asroot() {
    if [ "$(id -u)" = 0 ]; then run "$@"
    elif [ -n "$SUDO" ]; then run sudo -n "$@"
    else printf '$ %s\n  (skipped: needs root and sudo wants a password; run "sudo -v" first to include it)\n' "$*"; fi
  }
  sec "System"
  run date -u
  grep -E '^(PRETTY_NAME|VERSION_ID)=' /etc/os-release 2>/dev/null
  run uname -r
  run uptime -s
  sec "Installed files"
  run cat /opt/ohman/VERSION
  run ls -l /opt/ohman/ohman-helper /etc/systemd/system/$SVC /etc/systemd/system/multi-user.target.wants/$SVC /etc/modules-load.d/ohman-wmi.conf
  sec "Service"
  run systemctl is-enabled $SVC
  run systemctl is-active $SVC
  run systemctl show $SVC -p LoadState,UnitFileState,ActiveState,SubState,Result,ExecMainCode,ExecMainStatus,NRestarts,ActiveEnterTimestamp,InactiveEnterTimestamp
  run systemctl status $SVC --no-pager -l -n 30
  if [ "$(id -u)" = 0 ] || [ -n "$SUDO" ]; then asroot journalctl -u $SVC -b --no-pager -n 80
  else run journalctl -u $SVC -b --no-pager -n 80; echo "  (as a user this may show nothing; run sudo -v first for the full log)"; fi
  sec "Module and devices"
  run sh -c 'lsmod | grep -E "^(ohman_wmi|hp_wmi|msr) "'
  run ls -l /dev/ohman-wmi
  sec "Group"
  run getent group ohman
  if id -nG | tr ' ' '\n' | grep -qx ohman; then echo "this session IS in group ohman"; else echo "this session is NOT in group ohman"; fi
  if id -nG "$(id -un)" 2>/dev/null | tr ' ' '\n' | grep -qx ohman; then echo "the account IS in group ohman (a session that says NOT above needs a new login)"; else echo "the account is NOT in group ohman"; fi
  sec "Socket"
  run ls -ld /run/ohman
  run ls -l /run/ohman
  asroot stat -c '%n %U:%G %a %F' /run/ohman /run/ohman/helper.sock
  sec "SELinux / AppArmor"
  if command -v getenforce >/dev/null 2>&1; then
    run getenforce
    run ls -Z /opt/ohman/ohman-helper /etc/systemd/system/$SVC
    asroot sh -c 'journalctl -b --no-pager 2>/dev/null | grep -i "avc.*ohman" | tail -n 40'
  else echo "no SELinux tools (getenforce not found)"; fi
  run cat /sys/module/apparmor/parameters/enabled
  sec "Ohman's own check"
  if [ -x /opt/ohman/install.sh ]; then run /opt/ohman/install.sh --check; else echo "/opt/ohman/install.sh is not there"; fi
  sec "Ohman processes"
  run pgrep -a -f /opt/ohman/
}
scrub() {
  local u h
  u=$(id -un 2>/dev/null || true); h=$(hostname 2>/dev/null || cat /proc/sys/kernel/hostname 2>/dev/null || true)
  esc() { printf '%s' "$1" | sed 's/[][\.*^$/|]/\&/g'; }
  local args=(-e "s|$(esc "$HOME")|<home>|g")
  [ -n "$h" ] && args+=(-e "s/\b$(esc "$h")\b/<host>/g")
  [ ${#u} -ge 2 ] && args+=(-e "s/\b$(esc "$u")\b/<user>/g")
  sed "${args[@]}"
}
OUT="$HOME/ohman-helper-check.txt"
main </dev/null 2>&1 | scrub >"$OUT"
echo "Wrote $OUT. Please attach it to your GitHub issue."
