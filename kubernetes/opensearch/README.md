# OpenSearch Kubernetes deployment

This directory provisions the self-managed OpenSearch runtime used by Nexus.
It is separate from the large application manifests in `kubernetes/` so the
OpenSearch resources are defined once and are not duplicated in the dev and
test application deployments.

## Environment layout

Development and test use separate OpenSearch instances:

| Environment | Namespace | Kustomize overlay | OpenSearch Service |
| --- | --- | --- | --- |
| Development | `deeplynxv3-dev` | `overlays/development` | `opensearch-client` |
| Test | `deeplynx-test` | `overlays/test` | `opensearch-client` |

The overlays share the same single-node configuration, but they do not share
pods, Services, Secrets, PVCs, or data. The same YAML configuration is reused;
the runtime instances are isolated by namespace and storage.

Local Docker is separate from Kubernetes and also uses one OpenSearch node.

## Resources

The Kustomize layers have these responsibilities:

- `base/` defines the OpenSearch StatefulSet and Services.
- `base/dashboards.yaml` defines the version-matched OpenSearch Dashboards
  Deployment and internal Service.
- `overlays/single-node/` defines the shared one-node resource sizing and 50Gi
  `ReadWriteOnce` volume.
- `overlays/development/` selects the `deeplynxv3-dev` namespace.
- `overlays/test/` selects the `deeplynx-test` namespace.

The StatefulSet uses the pinned image
`opensearchproject/opensearch:2.19.1`, HTTPS on port `9200`, and a persistent
volume per OpenSearch node. Readiness and liveness probes call the local
OpenSearch cluster-health endpoint.

## Credentials

The admin password is never stored in Git. Both GitHub Actions environments
must provide a Secret named:

```text
OPENSEARCH_INITIAL_ADMIN_PASSWORD
```

The workflows use that GitHub Secret to create the namespaced Kubernetes
Secret:

```text
opensearch-admin-credentials
```

The OpenSearch container reads the Kubernetes Secret using the official
`OPENSEARCH_INITIAL_ADMIN_PASSWORD` environment variable.

Generate a password locally with:

```bash
printf 'A!9%s' "$(openssl rand -hex 24)"
```

Store the generated value in the appropriate GitHub environment. Do not put it
in a manifest, commit it, or print it in workflow output.

## Deploy

The development workflow applies:

```bash
kubectl apply -k kubernetes/opensearch/overlays/development
kubectl rollout status statefulset/opensearch \
  --namespace=deeplynxv3-dev \
  --timeout=10m
```

The test workflow applies the equivalent test overlay. A successful rollout
means the pod became ready and passed the OpenSearch health probe.

To render manifests without applying them:

```bash
kubectl kustomize kubernetes/opensearch/overlays/development
kubectl kustomize kubernetes/opensearch/overlays/test
```

## Service connectivity

The client Service is internal to Kubernetes. The environment-specific DNS
names are:

```text
opensearch-client.deeplynxv3-dev.svc:9200
opensearch-client.deeplynx-test.svc:9200
```

OpenSearch is not exposed publicly by these manifests. Application-level
indexing and search integration are intentionally outside this ticket.

## OpenSearch Dashboards

OpenSearch Dashboards is deployed with the same `2.19.1` version as OpenSearch
and is available only through the internal `opensearch-dashboards` Service.
For administrative access, use a temporary port-forward rather than exposing a
public ingress:

```bash
kubectl port-forward service/opensearch-dashboards 5601:5601 \
  --namespace=deeplynxv3-dev
```

Then open `http://localhost:5601`. The Dashboards server connects to the
internal `opensearch-client` Service over HTTPS. TLS verification is disabled
for this internal connection because the current OpenSearch deployment uses
self-signed certificates; public exposure is not part of this configuration.

Verify that the native Alerting and Notifications plugins are available after
the rollout:

```bash
bash kubernetes/opensearch/verify-plugins.sh deeplynxv3-dev
```

The script checks both the OpenSearch node plugins and the Dashboards plugins.
Run it with `deeplynx-test` for the test overlay.

## Email notification channel

Create the on-call email channel at runtime. The defaults match the SMTP
configuration used by project invitation emails:

```bash
export OPENSEARCH_INITIAL_ADMIN_PASSWORD='...'
bash kubernetes/opensearch/configure-email-channel.sh deeplynxv3-dev
```

The default recipients are:

- `Natalie.Hergesheimer@inl.gov`
- `jason.kuipers@inl.gov`
- `daniel.uribeporfirio@inl.gov`

Override the recipient list with `NOTIFICATION_EMAIL_RECIPIENTS` if needed.
The script uses the existing `mailhost.inl.gov:25` relay, `no-reply@inl.gov`
as the sender, and no TLS or SMTP credentials. Set `SMTP_SERVER`, `SMTP_PORT`,
`FROM_EMAIL`, or `NOTIFICATION_CONFIG_ID` to override those defaults.

The script uses a temporary local port-forward and does not store credentials
in Git. Re-running it with the same ID may return a conflict; inspect or
update the existing channel in Dashboards instead of creating duplicates.

## Storage and reset policy

Each environment has its own `ReadWriteOnce` PVC. Normal deployments update
the StatefulSet and preserve the PVC. They must not delete OpenSearch data.

Deleting a StatefulSet or PVC is a destructive operation and is not part of the
normal workflow. A one-time cleanup was used during the initial migration from
an older empty dev deployment; that cleanup has been removed from the workflow.

## Current limitation

Development and test currently share one physical Kubernetes worker. One
OpenSearch node is therefore intentional: multiple pods on the same worker
would not provide physical redundancy. Multi-node and multi-zone scheduling
requires additional independent workers and is documented as a hardware
constraint rather than silently presented as high availability.
