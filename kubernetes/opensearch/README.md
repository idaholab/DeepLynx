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

The test workflow applies the equivalent test overlay in `deeplynx-test`. A
successful rollout means the pod became ready and passed the OpenSearch health
probe.

The GitHub Actions workflows also wait for the OpenSearch Dashboards
Deployment when it is recreated. A one-time selector migration can be enabled
with the environment-specific repository variables below:

| Environment | GitHub Actions variable | Namespace |
| --- | --- | --- |
| Development | `RESET_OPENSEARCH_DEV=true` | `deeplynxv3-dev` |
| Test | `RESET_OPENSEARCH_TEST=true` | `deeplynx-test` |

These variables delete only the legacy `opensearch-dashboards` Deployment
before applying the current manifests. Set the relevant variable back to
`false` or remove it after the first successful deployment. The reset does not
delete the OpenSearch StatefulSet, PVC, or stored OpenSearch data.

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
the rollout. The plugin lists can be checked directly with `kubectl`:

```bash
kubectl exec deployment/opensearch-dashboards --namespace deeplynxv3-dev -- \
  /usr/share/opensearch-dashboards/bin/opensearch-dashboards-plugin list
kubectl exec opensearch-0 --namespace deeplynxv3-dev -- \
  /usr/share/opensearch/bin/opensearch-plugin list
```

Run the same commands with `deeplynx-test` for the test environment. The
expected plugins are:

- `opensearch-alerting`
- `opensearch-notifications`
- `opensearch-notifications-core`
- `alertingDashboards`
- `notificationsDashboards`

## Email notification channel

Configure the email channel manually in OpenSearch Dashboards. The SMTP
defaults should match the configuration used by project invitation emails:

- `Natalie.Hergesheimer@inl.gov`
- `jason.kuipers@inl.gov`
- `daniel.uribeporfirio@inl.gov`

- SMTP server: `mailhost.inl.gov`
- SMTP port: `25`
- Security/TLS: none
- Sender: `no-reply@inl.gov`
- Recipients: use an approved test address or the environment's configured
  notification recipients

After creating the channel, create a temporary Alerting monitor and trigger in
Dashboards, attach the email channel to the trigger, and confirm that the test
email arrives. Remove or disable the temporary monitor after verification.

The channel configuration and monitors are stored in OpenSearch. Normal pod
restarts and deployments preserve them as long as the environment's PVC is not
deleted.

## Storage and reset policy

Each environment has its own `ReadWriteOnce` PVC. Normal deployments update
the StatefulSet and preserve the PVC. They must not delete OpenSearch data.

Deleting a StatefulSet or PVC is a destructive operation and is not part of the
normal workflow. The optional reset variables above delete only the legacy
Dashboards Deployment, which is safe to recreate because its configuration is
stored in OpenSearch. Do not delete `data-opensearch-0` unless intentionally
resetting that environment's data.

## Current limitation

Development and test currently share one physical Kubernetes worker. One
OpenSearch node is therefore intentional: multiple pods on the same worker
would not provide physical redundancy. Multi-node and multi-zone scheduling
requires additional independent workers and is documented as a hardware
constraint rather than silently presented as high availability.
