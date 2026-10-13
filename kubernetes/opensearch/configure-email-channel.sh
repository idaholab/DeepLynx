#!/usr/bin/env bash

set -euo pipefail

namespace="${1:-deeplynxv3-dev}"
config_id="${NOTIFICATION_CONFIG_ID:-oncall-email}"
smtp_server="${SMTP_SERVER:-mailhost.inl.gov}"
smtp_port="${SMTP_PORT:-25}"
from_address="${FROM_EMAIL:-no-reply@inl.gov}"
to_address="${NOTIFICATION_EMAIL_RECIPIENTS:-Natalie.Hergesheimer@inl.gov,jason.kuipers@inl.gov,daniel.uribeporfirio@inl.gov}"
: "${OPENSEARCH_INITIAL_ADMIN_PASSWORD:?Set OPENSEARCH_INITIAL_ADMIN_PASSWORD in the environment}"

command -v jq >/dev/null || {
  printf 'jq is required\n' >&2
  exit 1
}

local_port=19200
response_file="$(mktemp)"
port_forward_log="$(mktemp)"
port_forward_pid=""

cleanup() {
  if [[ -n "${port_forward_pid}" ]]; then
    kill "${port_forward_pid}" 2>/dev/null || true
    wait "${port_forward_pid}" 2>/dev/null || true
  fi
  rm -f "${response_file}" "${port_forward_log}"
}

trap cleanup EXIT

kubectl port-forward "service/opensearch-client" "${local_port}:9200" \
  --namespace "${namespace}" >"${port_forward_log}" 2>&1 &
port_forward_pid=$!

for attempt in $(seq 1 30); do
  if curl -ksf "https://localhost:${local_port}/_cluster/health" \
    -u "admin:${OPENSEARCH_INITIAL_ADMIN_PASSWORD}" >/dev/null; then
    break
  fi
  if [[ "${attempt}" -eq 30 ]]; then
    cat "${port_forward_log}" >&2
    printf 'Timed out waiting for OpenSearch port-forward\n' >&2
    exit 1
  fi
  sleep 1
done

payload="$(jq -n \
  --arg config_id "${config_id}" \
  --arg smtp_server "${smtp_server}" \
  --argjson smtp_port "${smtp_port}" \
  --arg from_address "${from_address}" \
  --arg to_address "${to_address}" \
  '{
    config_id: $config_id,
    name: $config_id,
    config: {
      name: "OpenSearch On-Call Email",
      description: "Routes OpenSearch alerts to the on-call email recipients",
      config_type: "email",
      is_enabled: true,
      email: {
        host: $smtp_server,
        port: $smtp_port,
        method: "none",
        from_address: $from_address,
        to_address: $to_address
      }
    }
  }')"

http_status="$(curl -ksS -o "${response_file}" -w '%{http_code}' \
  -u "admin:${OPENSEARCH_INITIAL_ADMIN_PASSWORD}" \
  -H 'Content-Type: application/json' \
  -X POST "https://localhost:${local_port}/_plugins/_notifications/configs" \
  -d "${payload}")"

if [[ "${http_status}" -lt 200 || "${http_status}" -ge 300 ]]; then
  cat "${response_file}" >&2
  printf 'Notification channel creation failed with HTTP %s\n' "${http_status}" >&2
  exit 1
fi

printf 'Email notification channel configured in namespace %s for %s.\n' \
  "${namespace}" "${to_address}"
