# OpenSearch Kubernetes sizing

This document records the current OpenSearch infrastructure sizing and the
reasoning behind it. It covers provisioning only. Index mappings, indexing
pipelines, application search, monitoring, and alerting are separate work.

## Current sizing

| Environment | Nodes | Worker capacity | Storage | CPU | Memory | JVM heap |
| --- | ---: | --- | ---: | --- | --- | --- |
| Local Docker | 1 | Developer workstation | Docker volume | Docker-managed | Docker-managed | 512Mi |
| Development | 1 | One shared physical Kubernetes worker | 50Gi PVC | 500m request / 1 limit | 1Gi request / 2Gi limit | 512Mi |
| Test | 1 | Same shared physical Kubernetes worker | 50Gi PVC | 500m request / 1 limit | 1Gi request / 2Gi limit | 512Mi |

The Kubernetes values are intentionally the same for development and test so
both environments exercise the same OpenSearch resource profile. The exact
underlying worker hardware is managed outside this repository; the current
constraint is one shared physical worker, not a dedicated instance type.

## Storage rationale

The 50Gi allocation is an initial capacity for development and test functional
work. It is not based on production index growth because indexing and schema
design are out of scope for this ticket. Storage should be revisited when the
team has measurements for document volume, retention, replicas, query rate,
and expected growth.

Each OpenSearch node receives its own `ReadWriteOnce` PVC. The data volume is
not shared with Nexus application storage or with the other environment.

## Availability limitation

Development and test run on one shared physical Kubernetes worker. A second
OpenSearch pod on that same worker would not protect against worker failure,
so the current configuration deliberately uses one node.

Multi-node, multi-zone availability requires at least three independent worker
failure domains, plus zone-aware scheduling and one persistent volume per node.
That requirement is not currently achievable with the available hardware and
is the remaining infrastructure limitation for the multi-zone acceptance
criterion.

## Acceptance status for DL-3266

- Dev deployment and internal Service reachability: complete.
- Environment sizing and rationale: documented above.
- Multi-zone node distribution: blocked by the single-worker constraint.
- Provisioning as code: complete through Kubernetes StatefulSet, Services,
  PVC templates, Kustomize overlays, and GitHub Actions.
