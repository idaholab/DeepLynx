# OpenSearch local development

The local Docker Compose stack includes a single-node OpenSearch instance and
OpenSearch Dashboards. This follows the tutorial's development setup while
keeping the service on the existing `nexus-network` network.

## Start OpenSearch

```bash
docker compose up -d opensearch opensearch-dashboards
```

Set `OPENSEARCH_INITIAL_ADMIN_PASSWORD` in the root `.env` file before starting
the stack. Do not use a project name or a committed example password. Generate
a strong value locally, for example:

```bash
printf 'A!9%s' "$(openssl rand -hex 24)"
```

The password must be at least eight characters and include the character
classes required by OpenSearch.

OpenSearch uses the demo security configuration and is available at
`https://localhost:9200`. The development certificate is self-signed, so use
`-k` with curl:

```bash
curl -k -u admin:"$OPENSEARCH_INITIAL_ADMIN_PASSWORD" https://localhost:9200
curl -k -u admin:"$OPENSEARCH_INITIAL_ADMIN_PASSWORD" https://localhost:9200/_cluster/health
```

Dashboards is available at `http://localhost:5601`; sign in with the same
`admin` credentials.

## Application connection

Containers on `nexus-network` should use `https://opensearch:9200`, not
`localhost`. The API container receives this value through `OPENSEARCH_URL`,
along with `OPENSEARCH_USERNAME` and `OPENSEARCH_INITIAL_ADMIN_PASSWORD`.

The existing Nexus query endpoints remain PostgreSQL-backed. This change
provides the OpenSearch runtime required for adding an indexed search path
without exposing OpenSearch credentials to the browser or bypassing Nexus
organization and project authorization.

## Stop and reset

```bash
docker compose down
docker compose down -v  # also removes the local OpenSearch data volume
```
