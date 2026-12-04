#!/usr/bin/env bash
set -euo pipefail

warehouse=false
case "${1:-}" in
  --warehouse) warehouse=true ;;
  "") ;;
  *) printf '%s\n' 'Kullanım: ./scripts/dev-local.sh [--warehouse]' >&2; exit 2 ;;
esac
cd "$(dirname "$0")/.."
if [[ -f .env ]]; then
  set -a
  source ./.env
  set +a
fi

dotnet_bin=$(command -v dotnet || true)
dotnet_bin=${dotnet_bin:-"$HOME/.dotnet/dotnet"}
if [[ ! -x "$dotnet_bin" ]]; then
  printf '%s\n' '.NET 11 SDK bulunamadı.' >&2
  exit 1
fi
if [[ ! -d web/node_modules ]]; then
  npm --prefix web ci
fi

if "$warehouse"; then
  export Warehouse__BaseUrl=http://127.0.0.1:5272
  "$dotnet_bin" build src/Orderflow.Warehouse
fi
"$dotnet_bin" build src/Orderflow.Api
pids=()
cleanup() {
  if (( ${#pids[@]} )); then
    kill "${pids[@]}" 2>/dev/null || true
    wait "${pids[@]}" 2>/dev/null || true
  fi
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

if "$warehouse"; then
  "$dotnet_bin" src/Orderflow.Warehouse/bin/Debug/net11.0/Orderflow.Warehouse.dll --urls http://127.0.0.1:5272 &
  pids+=("$!")
fi
"$dotnet_bin" src/Orderflow.Api/bin/Debug/net11.0/Orderflow.Api.dll --urls http://127.0.0.1:5271 &
pids+=("$!")
(cd web && exec node node_modules/@angular/cli/bin/ng.js serve) &
pids+=("$!")
printf '%s\n' 'Orderflow http://127.0.0.1:4200'
while kill -0 "${pids[@]}" 2>/dev/null; do
  sleep 1
done
printf '%s\n' 'Bir geliştirme servisi kapandı. Yukarıdaki günlükleri kontrol edin.' >&2
exit 1
