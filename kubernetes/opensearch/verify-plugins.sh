#!/usr/bin/env bash

set -euo pipefail

namespace="${1:-deeplynxv3-dev}"
opensearch_pod="${2:-opensearch-0}"

opensearch_plugins="$(kubectl exec "${opensearch_pod}" --namespace "${namespace}" -- \
  /usr/share/opensearch/bin/opensearch-plugin list)"

for plugin in opensearch-alerting opensearch-notifications opensearch-notifications-core; do
  if ! grep -qx "${plugin}" <<<"${opensearch_plugins}"; then
    printf 'Missing OpenSearch plugin: %s\n' "${plugin}" >&2
    exit 1
  fi
done

dashboards_plugins="$(kubectl exec deployment/opensearch-dashboards --namespace "${namespace}" -- \
  /usr/share/opensearch-dashboards/bin/opensearch-dashboards-plugin list)"

for plugin in alertingDashboards notificationsDashboards; do
  if ! grep -qx "${plugin}" <<<"${dashboards_plugins}"; then
    printf 'Missing OpenSearch Dashboards plugin: %s\n' "${plugin}" >&2
    exit 1
  fi
done

printf 'OpenSearch Alerting and Notifications plugins are installed in %s.\n' "${namespace}"
