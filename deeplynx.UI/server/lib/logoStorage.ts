// server/lib/logoStorage.ts
//
// Shared logic behind the organization/project logo routes, factored out of
// the two nearly-identical Next route files (which differed only by the
// "org-"/"project-" filename prefix). Framework-free — no Express/Next
// types — so it's trivially unit-testable without a running server.
import path from "path";

export const MAX_LOGO_FILE_SIZE = 5 * 1024 * 1024;

export const ALLOWED_LOGO_MIME_TYPES = [
  "image/png",
  "image/jpeg",
  "image/jpg",
  "image/svg+xml",
  "image/webp",
];

const MIME_TO_EXTENSION: Record<string, string> = {
  "image/png": "png",
  "image/jpeg": "jpg",
  "image/jpg": "jpg",
  "image/svg+xml": "svg",
  "image/webp": "webp",
};

export const EXTENSION_TO_MIME: Record<string, string> = {
  png: "image/png",
  jpg: "image/jpeg",
  jpeg: "image/jpeg",
  svg: "image/svg+xml",
  webp: "image/webp",
};

export const LOGO_FILE_EXTENSIONS = ["png", "jpg", "jpeg", "svg", "webp"];

export function getExtensionFromMimeType(mimeType: string): string {
  return MIME_TO_EXTENSION[mimeType] || "png";
}

export function getLogoDir(): string {
  if (process.env.LOGO_STORAGE_DIRECTORY) {
    return process.env.LOGO_STORAGE_DIRECTORY;
  }

  if (process.env.STORAGE_DIRECTORY) {
    return path.join(process.env.STORAGE_DIRECTORY, "images");
  }

  return path.join(process.cwd(), "public", "images");
}

/** e.g. logoFileName("org", 12, "png") -> "org-12-logo.png" */
export function logoFileName(prefix: string, id: string, extension: string): string {
  return `${prefix}-${id}-logo.${extension}`;
}
