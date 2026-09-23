// page.tsx today reads organizationId from the org cookie (falling back to
// auth() session, which has no browser equivalent — the cookie is always
// populated by the time this route is reachable via OrganizationSessionProvider,
// so the fallback path is unreachable in practice) and renders
// <DataSchema mode="tabs" organizationId={organizationId} />.
import DataSchema from "@/app/(home)/data_schema/components/DataSchema";
import { useOrganizationSession } from "@/app/contexts/OrganizationSessionProvider";

export default function DataSchemaAdapter() {
  const { organization } = useOrganizationSession();
  const organizationId = organization
    ? Number(organization.organizationId)
    : undefined;

  return <DataSchema mode="tabs" organizationId={organizationId} />;
}
