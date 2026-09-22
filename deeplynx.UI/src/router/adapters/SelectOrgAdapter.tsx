// page.tsx today: (auth-disabled path) builds a mock session and renders
// immediately; (normal path) auth(), redirect /login/signin if no session;
// both paths fetch organizations-for-user and, per org, its users; renders
// <SelectOrgClient session organizations initialUsersByOrg />.
// The session read goes through the app's auth seam (useSafeSession) instead
// of NextAuth's server-only auth() — same seam AuthGuard/RBACContext already use.
import { Navigate, useLoaderData, type LoaderFunction } from "react-router-dom";
import SelectOrgClient from "@/app/(orgSelection)/select-org/SelectOrgClient";
import { UserResponseDto } from "@/app/(home)/types/responseDTOs";
import { getAllOrganizationsForUser } from "@/app/lib/client_service/organization_services.client";
import { getAllUsers } from "@/app/lib/client_service/user_services.client";
import { useSafeSession } from "@/app/hooks/useSafeSession";

type LoaderData = {
  organizations: Awaited<ReturnType<typeof getAllOrganizationsForUser>>["items"];
  initialUsersByOrg: Record<number, UserResponseDto[]>;
};

export const selectOrgLoader: LoaderFunction = async () => {
  const { items: organizations } = await getAllOrganizationsForUser(true);

  const usersByOrg = await Promise.all(
    organizations.map((org) => getAllUsers(org.id as number)),
  );

  const initialUsersByOrg: Record<number, UserResponseDto[]> = {};
  organizations.forEach((org, index) => {
    initialUsersByOrg[Number(org.id)] = usersByOrg[index].items;
  });

  return { organizations, initialUsersByOrg } satisfies LoaderData;
};

export default function SelectOrgAdapter() {
  const { organizations, initialUsersByOrg } = useLoaderData() as LoaderData;
  const { data: session, status } = useSafeSession();
  const isAuthDisabled =
    process.env.NEXT_PUBLIC_DISABLE_FRONTEND_AUTHENTICATION === "true";

  if (!isAuthDisabled) {
    if (status === "loading") return null;
    if (status === "unauthenticated" || !session) {
      return <Navigate to="/login/signin" replace />;
    }
  }

  if (!session) return null;

  return (
    <SelectOrgClient
      session={session}
      organizations={organizations}
      initialUsersByOrg={initialUsersByOrg}
    />
  );
}
