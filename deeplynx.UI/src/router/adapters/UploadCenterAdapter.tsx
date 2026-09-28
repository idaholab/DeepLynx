// page.tsx today: `export default async function Page() { return <UploadCenterClient />; }`
// No data fetch, no props — a route adapter is just a re-export.
import UploadCenterClient from "@/features/upload-center/UploadCenterClient";

export default function UploadCenterAdapter() {
  return <UploadCenterClient />;
}
