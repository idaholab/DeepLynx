# OpenSearch Kubernetes deployment

This directory contains the shared OpenSearch resources and environment
overlays. It is intentionally separate from the application manifests so the
cluster is not duplicated in `development.yaml` and `sandbox.yaml`.

The development overlay provisions one OpenSearch node with a 50Gi persistent
volume. Local Docker remains a separate single-node setup. The admin password
is supplied at deployment time
through the `opensearch-admin-credentials` Secret; credentials are not stored
in Git. Generate a value with `printf 'A!9%s' "$(openssl rand -hex 24)"` and
store it in the `OPENSEARCH_INITIAL_ADMIN_PASSWORD` GitHub Secret.

Build the development manifest locally with:

```bash
kubectl kustomize kubernetes/opensearch/overlays/development
```

The API will later connect through the in-cluster `opensearch-client` Service on
port `9200`. This first step only defines the cluster; deployment workflow
changes and API wiring are intentionally handled separately.
