#!/usr/bin/env bash
# Updates a running RcloneFileWatcher web GUI in an LXC container (Debian/Ubuntu, systemd) from
# the development machine: publishes the web project, uploads the package over SSH and replaces
# the application files in place. The previous version is kept next to the installation and is
# put back automatically if the new one does not come up.
#
# Usage:
#   ./deploy/update-lxc.sh [user@host]
#
# The server is the first argument; when it is omitted the script asks for it. A bare host or
# address (no "user@") means root@host, because the update needs root on the server.
#
# Optional environment:
#   SERVICE=<unit>           systemd unit that runs the GUI    (default: auto-detected)
#   APP_DIR=<path>           install directory on the server   (default: the unit's WorkingDirectory)
#   PORT=<n>                 port for the health check         (default: from Gui:Urls, else 5005)
#   SELF_CONTAINED=auto|true|false   bundle the .NET runtime   (default: auto = as installed now)
#   RID=linux-x64|linux-arm64        runtime identifier        (default: from the server's CPU)
#   DRY_RUN=1                inspect the server and build the package, change nothing
#   PACKAGE_ONLY=1           build the package only, do not contact the server
#   ROLLBACK=1               put the previous application files (<APP_DIR>.prev) back and
#                            restart; the configuration stays as it is now
#   FORCE=1                  update even while rclone is syncing (that sync is interrupted)
#   PRINT_SERVER_SCRIPT=1    print the part that runs on the server and exit
#
# What an update keeps: everything in the install directory that is not part of the published
# application - RcloneFileWatcherCoreConfig.cfg, gui-auth.json, notifications.json, keys/,
# gui-cert.*, your rclone scripts, the rclone binary, logs - plus the server's own
# appsettings.json and any extra locales/*.json. Only the application files are replaced, and
# wwwroot/ is replaced as a whole so no stale assets remain.
set -euo pipefail

HOST="${1:-}"   # resolved by resolve_host once it is known that the server is needed
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PROJECT="$ROOT/RcloneFileWatcherCore.Web/RcloneFileWatcherCore.Web.csproj"
APP_NAME="RcloneFileWatcherCore.Web"
OUT_DIR="$ROOT/RcloneFileWatcherCore.Web/bin/deploy"   # under bin/, so git ignores it

# Per-installation state. Never shipped from this machine (a stray local copy would be picked
# up by the publish) and never overwritten on the server.
STATE_FILES="RcloneFileWatcherCoreConfig.cfg gui-auth.json notifications.json keys gui-cert.pfx gui-cert.crt"

log() { printf '\n==> %s\n' "$*"; }
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

# ------------------------------------------------------------------------------------------
# The part that runs on the server (piped to "bash -s" over SSH). Parameters arrive as
# environment variables: MODE (preflight|apply|rollback), APP_NAME, SERVICE, APP_DIR, PORT,
# FORCE, STATE_FILES, PKG.
# ------------------------------------------------------------------------------------------
server_script() {
  cat <<'SERVER'
set -euo pipefail

say() { printf '[server] %s\n' "$*"; }
die() { printf '[server] ERROR: %s\n' "$*" >&2; exit 1; }

# Prints the body of GET /api/status (anonymous, cheap) and fails unless the GUI answers 200.
status_json() {
  local url="$SCHEME://$PROBE_HOST:$PROBE_PORT/api/status" resp
  if command -v curl >/dev/null 2>&1; then curl -fsk --max-time 5 "$url"; return $?; fi
  if command -v wget >/dev/null 2>&1; then wget -qO- --no-check-certificate --timeout=5 "$url"; return $?; fi
  [ "$SCHEME" = http ] || return 2
  resp="$( (exec 3<>"/dev/tcp/$PROBE_HOST/$PROBE_PORT" \
            && printf 'GET /api/status HTTP/1.0\r\nHost: %s\r\n\r\n' "$PROBE_HOST" >&3 \
            && cat <&3) 2>/dev/null )" || return 1
  case "$resp" in
    "HTTP/"*" 200 "*) printf '%s\n' "${resp##*$'\n'}" ;;
    *) return 1 ;;
  esac
}

rclone_busy() {
  local body
  body="$(status_json 2>/dev/null || true)"
  case "$body" in *'"rcloneRunning":true'*) return 0 ;; *) return 1 ;; esac
}

wait_healthy() {
  local i
  if [ "$CAN_PROBE" = yes ]; then
    for i in $(seq 1 60); do
      if status_json >/dev/null 2>&1; then return 0; fi
      sleep 1
    done
    return 1
  fi
  # https endpoint and neither curl nor wget: settle for "still running after 15 seconds".
  sleep 15
  systemctl is-active -q "$SERVICE"
}

# Puts back the application files the last update replaced. Each entry the update installed is
# removed first, so files that are new in the newer version do not linger. With "yes" the
# configuration and other state saved at update time are restored too - right after a failed
# update that is exactly the pre-update installation. A manual rollback passes "no": whatever
# was configured since the update stays.
restore_previous() {
  local with_state="$1" name
  [ -f "$PREV/.update-entries" ] || die "$PREV holds no version saved by this script"
  while IFS= read -r name; do
    [ -n "$name" ] || continue
    rm -rf "${APP_DIR:?}/$name"
    if [ -e "$PREV/$name" ]; then cp -a "$PREV/$name" "$APP_DIR/"; fi
  done < "$PREV/.update-entries"
  if [ "$with_state" = yes ]; then
    for name in $STATE_FILES appsettings.json; do
      if [ -e "$PREV/$name" ]; then
        rm -rf "${APP_DIR:?}/$name"
        cp -a "$PREV/$name" "$APP_DIR/"
      fi
    done
  fi
}

main() {
  [ "$(id -u)" -eq 0 ] || die "this needs root on the server (connect as root@host)"
  command -v systemctl >/dev/null 2>&1 || die "systemctl not found - the GUI is expected to run as a systemd service"

  # --- which service, which directory ---------------------------------------------------
  if [ -z "$SERVICE" ]; then
    local units=()
    mapfile -t units < <(grep -Fls -- "$APP_NAME" /etc/systemd/system/*.service 2>/dev/null || true)
    case "${#units[@]}" in
      1) SERVICE="$(basename "${units[0]}")" ;;
      0) die "no unit in /etc/systemd/system starts $APP_NAME - pass SERVICE=<unit> (and APP_DIR=<path>)" ;;
      *) die "several units start $APP_NAME (${units[*]}) - pass SERVICE=<unit>" ;;
    esac
  fi
  systemctl cat "$SERVICE" >/dev/null 2>&1 || die "systemd unit '$SERVICE' does not exist"

  if [ -z "$APP_DIR" ]; then
    APP_DIR="$(systemctl show -p WorkingDirectory --value "$SERVICE" 2>/dev/null || true)"
    APP_DIR="${APP_DIR#-}"
    APP_DIR="${APP_DIR#!}"
  fi
  APP_DIR="${APP_DIR%/}"
  [ -n "$APP_DIR" ] || die "unit $SERVICE has no WorkingDirectory - pass APP_DIR=<path>"
  [ -f "$APP_DIR/$APP_NAME.dll" ] || die "$APP_DIR does not contain $APP_NAME.dll - this script updates an existing installation"
  PREV="$APP_DIR.prev"

  # --- how it is installed --------------------------------------------------------------
  local installed=framework-dependent
  if [ -f "$APP_DIR/libcoreclr.so" ]; then installed=self-contained; fi

  local dotnet_bin runtimes dotnet10=no
  dotnet_bin="$(systemctl show -p ExecStart --value "$SERVICE" 2>/dev/null | sed -n 's/.*path=\([^ ;]*\).*/\1/p' | head -n1 || true)"
  if [ "$(basename "${dotnet_bin:-none}")" != dotnet ]; then
    dotnet_bin="$(command -v dotnet 2>/dev/null || true)"
  fi
  if [ -n "$dotnet_bin" ]; then
    runtimes="$("$dotnet_bin" --list-runtimes 2>/dev/null || true)"
    case "$runtimes" in *"Microsoft.AspNetCore.App 10."*) dotnet10=yes ;; esac
  fi

  local rid=unknown
  case "$(uname -m)" in
    x86_64) rid=linux-x64 ;;
    aarch64) rid=linux-arm64 ;;
  esac

  # --- where the GUI listens (for the health check) -------------------------------------
  local urls=""
  if [ -n "$PORT" ]; then
    urls="http://127.0.0.1:$PORT"
  else
    # Gui:Urls from the unit (environment or command line), then appsettings.json, then the default.
    urls="$(systemctl cat "$SERVICE" 2>/dev/null | grep -oiE 'Gui(__|:)Urls=[^ ";]+' | head -n1 | cut -d= -f2- || true)"
    if [ -z "$urls" ] && [ -f "$APP_DIR/appsettings.json" ]; then
      urls="$(grep -oE '"Urls"[[:space:]]*:[[:space:]]*"[^"]+"' "$APP_DIR/appsettings.json" | head -n1 | sed -E 's/.*"([^"]+)"$/\1/' || true)"
    fi
    [ -n "$urls" ] || urls="http://localhost:5005"
  fi
  local url="${urls%%;*}" rest
  SCHEME="${url%%://*}"
  rest="${url#*://}"
  rest="${rest%%/*}"
  PROBE_HOST="${rest%:*}"
  PROBE_PORT="${rest##*:}"
  case "$PROBE_HOST" in 0.0.0.0 | '*' | '+' | '[::]' | '') PROBE_HOST=127.0.0.1 ;; esac
  if ! [[ "$PROBE_PORT" =~ ^[0-9]+$ ]]; then
    if [ "$SCHEME" = https ]; then PROBE_PORT=443; else PROBE_PORT=80; fi
  fi
  CAN_PROBE=yes
  if [ "$SCHEME" != http ] && ! command -v curl >/dev/null 2>&1 && ! command -v wget >/dev/null 2>&1; then
    CAN_PROBE=no
  fi

  case "$MODE" in
    preflight)
      local busy=no
      if rclone_busy; then busy=yes; fi
      echo "@@SERVICE=$SERVICE"
      echo "@@APP_DIR=$APP_DIR"
      echo "@@INSTALLED=$installed"
      echo "@@DOTNET10=$dotnet10"
      echo "@@RID=$rid"
      echo "@@URL=$SCHEME://$PROBE_HOST:$PROBE_PORT"
      echo "@@ACTIVE=$(systemctl is-active "$SERVICE" 2>/dev/null || true)"
      echo "@@RCLONE_BUSY=$busy"
      echo "@@OWNER=$(stat -c '%U:%G' "$APP_DIR")"
      if [ -d "$PREV" ]; then echo "@@PREVIOUS=yes"; else echo "@@PREVIOUS=no"; fi
      ;;

    apply)
      [ -f "$PKG" ] || die "package $PKG was not uploaded"
      if [ "$FORCE" != 1 ] && rclone_busy; then
        die "rclone is syncing right now - wait for it to finish, or re-run with FORCE=1 to interrupt it"
      fi

      # TMP_DIR is global on purpose: the EXIT trap runs after main() has returned.
      local tmp src owner name
      TMP_DIR="$(mktemp -d)"
      trap 'rm -rf "$TMP_DIR"' EXIT
      tmp="$TMP_DIR"
      tar --no-same-owner -xzf "$PKG" -C "$tmp"
      src="$tmp/package"
      [ -f "$src/$APP_NAME.dll" ] || die "the package does not contain $APP_NAME.dll"

      # The package must never touch this installation's state or its settings.
      for name in $STATE_FILES; do rm -rf "${src:?}/$name"; done
      if [ -f "$APP_DIR/appsettings.json" ]; then rm -f "$src/appsettings.json"; fi
      ( cd "$src" && find . -mindepth 1 -maxdepth 1 -printf '%P\n' ) > "$tmp/entries"
      owner="$(stat -c '%U:%G' "$APP_DIR")"

      say "stopping $SERVICE"
      systemctl stop "$SERVICE"

      # Keep what is about to be replaced, plus the state, so a failed update can be undone.
      say "keeping the current version in $PREV"
      rm -rf "$PREV"
      mkdir -p "$PREV"
      while IFS= read -r name; do
        if [ -e "$APP_DIR/$name" ]; then cp -a "$APP_DIR/$name" "$PREV/"; fi
      done < "$tmp/entries"
      for name in $STATE_FILES appsettings.json; do
        if [ -e "$APP_DIR/$name" ] && [ ! -e "$PREV/$name" ]; then cp -a "$APP_DIR/$name" "$PREV/"; fi
      done
      cp "$tmp/entries" "$PREV/.update-entries"

      say "installing the new version into $APP_DIR"
      rm -rf "${APP_DIR:?}/wwwroot"
      cp -a "$src"/. "$APP_DIR"/
      while IFS= read -r name; do chown -R "$owner" "$APP_DIR/$name"; done < "$tmp/entries"
      if [ -f "$APP_DIR/$APP_NAME" ]; then chmod +x "$APP_DIR/$APP_NAME"; fi

      say "starting $SERVICE"
      systemctl start "$SERVICE"
      if wait_healthy; then
        rm -f "$PKG"
        say "update finished - $SERVICE is up at $SCHEME://$PROBE_HOST:$PROBE_PORT (previous version kept in $PREV)"
        return 0
      fi

      say "the new version did not come up - putting the previous one back" >&2
      journalctl -u "$SERVICE" -n 40 --no-pager >&2 || true
      systemctl stop "$SERVICE" || true
      restore_previous yes
      systemctl start "$SERVICE"
      rm -f "$PKG"
      if wait_healthy; then
        die "update failed; the previous version is running again"
      fi
      die "update failed and the previous version did not come back either - check: journalctl -u $SERVICE"
      ;;

    rollback)
      [ -d "$PREV" ] || die "there is no previous version in $PREV"
      say "stopping $SERVICE"
      systemctl stop "$SERVICE"
      say "restoring the previous application files from $PREV (configuration is left as it is)"
      restore_previous no
      say "starting $SERVICE"
      systemctl start "$SERVICE"
      wait_healthy || die "the previous version did not come up - check: journalctl -u $SERVICE"
      say "rollback finished - $SERVICE is up at $SCHEME://$PROBE_HOST:$PROBE_PORT"
      ;;

    *) die "unknown MODE '$MODE'" ;;
  esac
}

main
SERVER
}

if [ "${PRINT_SERVER_SCRIPT:-0}" = 1 ]; then
  server_script
  exit 0
fi

# ------------------------------------------------------------------------------------------
# Local part
# ------------------------------------------------------------------------------------------
SSH_OPTS=()
SSH_DIR=""
cleanup() {
  if [ -n "$SSH_DIR" ]; then
    ssh "${SSH_OPTS[@]}" -O exit "$HOST" >/dev/null 2>&1 || true
    rm -rf "$SSH_DIR"
  fi
}
trap cleanup EXIT

# The server comes from the first argument; without it, ask (input is echoed - it is an
# address, not a secret). Nothing is stored: no address lives in this script.
resolve_host() {
  if [ -z "$HOST" ]; then
    [ -t 0 ] || die "no server given - pass it as the first argument: ./deploy/update-lxc.sh user@host"
    read -r -p "Server to update (user@host, or just the host for root@host): " HOST
  fi
  HOST="${HOST//[[:space:]]/}"
  [ -n "$HOST" ] || die "no server given"
  case "$HOST" in
    -*) die "'$HOST' is not a server address" ;;
    *@*) ;;
    *) HOST="root@$HOST" ;;
  esac
}

# One SSH connection for all steps, so a password or passphrase is asked for only once.
open_ssh() {
  command -v ssh >/dev/null 2>&1 || die "ssh is required"
  command -v scp >/dev/null 2>&1 || die "scp is required"
  SSH_DIR="$(mktemp -d)"
  SSH_OPTS=(-o ControlMaster=auto -o "ControlPath=$SSH_DIR/%C" -o ControlPersist=300 -o ConnectTimeout=10)
}

# Runs the server part in the given mode; REMOTE_PKG is the uploaded package (apply only).
on_server() {
  local mode="$1" env
  env="$(printf '%s=%q ' MODE "$mode" APP_NAME "$APP_NAME" SERVICE "${SERVICE:-}" APP_DIR "${APP_DIR:-}" \
    PORT "${PORT:-}" FORCE "${FORCE:-0}" STATE_FILES "$STATE_FILES" PKG "${REMOTE_PKG:-}")"
  ssh "${SSH_OPTS[@]}" "$HOST" "$env bash -s" < <(server_script)
}

declare -A INFO=()
preflight() {
  local line kv
  log "Inspecting $HOST"
  while IFS= read -r line; do
    case "$line" in
      @@*=*) kv="${line#@@}"; INFO["${kv%%=*}"]="${kv#*=}" ;;
      *) printf '%s\n' "$line" ;;
    esac
  done < <(on_server preflight)
  [ -n "${INFO[SERVICE]:-}" ] || die "could not inspect the server (see the message above)"
  printf '    service:    %s (%s)\n' "${INFO[SERVICE]}" "${INFO[ACTIVE]}"
  printf '    directory:  %s (owner %s)\n' "${INFO[APP_DIR]}" "${INFO[OWNER]}"
  printf '    installed:  %s, ASP.NET Core 10 runtime on the server: %s\n' "${INFO[INSTALLED]}" "${INFO[DOTNET10]}"
  printf '    listens at: %s\n' "${INFO[URL]}"
  printf '    rclone syncing now: %s, previous version kept: %s\n' "${INFO[RCLONE_BUSY]}" "${INFO[PREVIOUS]}"
}

build_package() {
  local rid="$1" self_contained="$2" stage="$OUT_DIR/package" name
  command -v dotnet >/dev/null 2>&1 || die "the .NET SDK (dotnet) is required to publish"
  log "Publishing $APP_NAME ($rid, self-contained: $self_contained)"
  rm -rf "$OUT_DIR"
  mkdir -p "$stage"
  dotnet publish "$PROJECT" -c Release -r "$rid" --self-contained "$self_contained" --nologo \
    -p:PublishSingleFile=false -p:DebugType=none -p:DebugSymbols=false \
    -p:AllowedReferenceRelatedFileExtensions=none -o "$stage"
  for name in $STATE_FILES; do rm -rf "${stage:?}/$name"; done
  [ -f "$stage/$APP_NAME.dll" ] && [ -d "$stage/wwwroot" ] && [ -d "$stage/locales" ] \
    || die "the publish output in $stage is incomplete (expected $APP_NAME.dll, wwwroot/ and locales/)"
  PACKAGE="$OUT_DIR/rclonefilewatcher-web-$rid.tar.gz"
  tar -C "$OUT_DIR" -czf "$PACKAGE" package
  log "Package: $PACKAGE ($(du -h "$PACKAGE" | cut -f1))"
}

PACKAGE=""

if [ "${PACKAGE_ONLY:-0}" = 1 ]; then
  self_contained="${SELF_CONTAINED:-false}"
  [ "$self_contained" = auto ] && self_contained=false
  build_package "${RID:-linux-x64}" "$self_contained"
  exit 0
fi

resolve_host
open_ssh
preflight

if [ "${ROLLBACK:-0}" = 1 ]; then
  [ "${INFO[PREVIOUS]}" = yes ] || die "the server has no previous version (${INFO[APP_DIR]}.prev)"
  if [ "${DRY_RUN:-0}" = 1 ]; then
    log "DRY_RUN: would restore ${INFO[APP_DIR]}.prev and restart ${INFO[SERVICE]}"
    exit 0
  fi
  log "Rolling back ${INFO[SERVICE]} on $HOST"
  SERVICE="${INFO[SERVICE]}" APP_DIR="${INFO[APP_DIR]}" on_server rollback
  exit 0
fi

if [ "${INFO[RCLONE_BUSY]}" = yes ] && [ "${FORCE:-0}" != 1 ]; then
  die "rclone is syncing on the server right now - wait for it to finish, or re-run with FORCE=1"
fi

rid="${RID:-${INFO[RID]}}"
[ "$rid" != unknown ] || die "unsupported server CPU - pass RID=<runtime identifier>"

self_contained="${SELF_CONTAINED:-auto}"
if [ "$self_contained" = auto ]; then
  if [ "${INFO[INSTALLED]}" = self-contained ]; then self_contained=true; else self_contained=false; fi
fi
if [ "$self_contained" = false ] && [ "${INFO[DOTNET10]}" != yes ]; then
  die "the server has no ASP.NET Core 10 runtime - install aspnetcore-runtime-10.0 there, or re-run with SELF_CONTAINED=true"
fi

build_package "$rid" "$self_contained"

if [ "${DRY_RUN:-0}" = 1 ]; then
  log "DRY_RUN: would upload the package and update ${INFO[SERVICE]} in ${INFO[APP_DIR]} - nothing was changed"
  exit 0
fi

REMOTE_PKG="/tmp/rclonefilewatcher-web-update-$$.tar.gz"
log "Uploading to $HOST"
scp "${SSH_OPTS[@]}" -q "$PACKAGE" "$HOST:$REMOTE_PKG"

log "Updating ${INFO[SERVICE]} on $HOST"
SERVICE="${INFO[SERVICE]}" APP_DIR="${INFO[APP_DIR]}" on_server apply
log "Done. To undo: ROLLBACK=1 ./deploy/update-lxc.sh $HOST"
