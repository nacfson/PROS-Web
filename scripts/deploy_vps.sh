#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VPS_HOST="${1:-pros-web}"
PUBLISH_DIR="/tmp/pros-web-publish"

export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="$HOME/.dotnet"

echo "1) Building client bundle..."
(cd "$ROOT/client" && npm run build)

echo "2) Publishing self-contained Linux x64 release..."
rm -rf "$PUBLISH_DIR"
dotnet publish "$ROOT/server/Pros.Server.csproj" -c Release -r linux-x64 --self-contained true -o "$PUBLISH_DIR"

echo "3) Uploading release atomically to $VPS_HOST..."
tar -C "$PUBLISH_DIR" -czf - . | ssh -o BatchMode=yes "$VPS_HOST" '
  sudo mkdir -p /opt/pros-web.next &&
  sudo rm -rf /opt/pros-web.next/* &&
  sudo tar -xzf - -C /opt/pros-web.next &&
  sudo chmod +x /opt/pros-web.next/Pros.Server &&
  sudo chown -R admin:admin /opt/pros-web.next &&
  sudo systemctl stop pros-web 2>/dev/null || true &&
  sudo rm -rf /opt/pros-web.prev &&
  if [ -d /opt/pros-web ]; then sudo mv /opt/pros-web /opt/pros-web.prev; fi &&
  sudo mv /opt/pros-web.next /opt/pros-web &&
  sudo rm -rf /opt/pros-web.prev &&
  sudo systemctl start pros-web
'

rm -rf "$PUBLISH_DIR"
echo "4) Verifying VPS service..."
ssh -o BatchMode=yes "$VPS_HOST" 'sudo systemctl is-active pros-web nginx && curl -sf http://127.0.0.1/api/health'
echo ""
echo "Deploy complete."
