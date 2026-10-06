# OpenSearch Kubernetes sizing

This documents the OpenSearch infrastructure currently supported by the
repository. Application indexing and search schema are intentionally outside
this scope.

## Current environments

| Environment | OpenSearch nodes | Kubernetes worker capacity | Storage | Resources | Rationale |
| --- | ---: | --- | ---: | --- | --- |
| Local Docker | 1 | Developer workstation | Docker volume | 512Mi JVM heap | Keeps local development lightweight. |
| Development | 1 | One shared physical Kubernetes worker | 50Gi PVC | 500m CPU / 1Gi request; 1 CPU / 2Gi limit; 512Mi JVM heap | Matches the available shared hardware. A second pod would not provide physical redundancy. |
| Test | 1 | Same shared physical Kubernetes worker | 50Gi PVC | Same as development | Keeps test behavior consistent with development until additional workers are available. |

The PVC uses `ReadWriteOnce` because OpenSearch data is owned by one node. The
50Gi allocation is an initial development/test capacity for functional testing;
it should be revisited after index growth and retention requirements are known.

## Availability limitation

Development and test currently run on one shared physical Kubernetes worker.
They therefore do not provide node or availability-zone redundancy. Satisfying
multi-node, multi-zone availability requires at least three independent worker
failure domains and is intentionally blocked by the current hardware capacity.

## Provisioning

The shared OpenSearch StatefulSet and Services are defined under
`kubernetes/opensearch/base`. The `single-node` overlay contains the shared
resource sizing, while the `development` and `test` overlays provide only
their namespaces. GitHub Actions applies the appropriate overlay for each
environment.
