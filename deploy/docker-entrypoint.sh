#!/usr/bin/env bash
set -euo pipefail

mkdir -p /app/storage/secrets
chmod 700 /app/storage/secrets || true

TOKEN_FILE="/app/storage/secrets/admin.token"
echo "=============================================================================="
echo "Free & Open Source by advast · 可闻奇门 (https://ace.lc) · 严禁倒卖"
echo "若您是付费购得本项目，请立即申请退款并举报倒卖者 | Anthropic/Claude Prohibited"
echo "=============================================================================="

if [ -z "${AITRADE_ADMIN_TOKEN:-}" ]; then
  if [ ! -s "${TOKEN_FILE}" ]; then
    head -c 16 /dev/urandom | od -An -tx1 | tr -d ' \n' > "${TOKEN_FILE}"
    echo >> "${TOKEN_FILE}"
    chmod 600 "${TOKEN_FILE}" || true
    GENERATED_FLAG="Auto-generated"
  else
    GENERATED_FLAG="Loaded"
  fi
  export AITRADE_ADMIN_TOKEN="$(tr -d '\r\n' < "${TOKEN_FILE}")"
  echo "[AUTH] ${GENERATED_FLAG} admin login token: ${AITRADE_ADMIN_TOKEN}"
  echo "[AUTH] Saved to ${TOKEN_FILE} (0600). Copy it to sign in at http://127.0.0.1:8098"
else
  echo "[AUTH] Using AITRADE_ADMIN_TOKEN provided via environment/.env"
fi

echo "=============================================================================="
exec dotnet /app/AiTrade.Host.dll
