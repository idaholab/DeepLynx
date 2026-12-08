export function formatTotalCount(count: number, isApproximate: boolean): string {
  return `${count.toLocaleString("en-US")}${isApproximate ? "+" : ""}`;
}
