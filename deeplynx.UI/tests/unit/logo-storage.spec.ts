// tests/unit/logo-storage.spec.ts

import { expect, test } from "@playwright/test";
import path from "path";
import {
  ALLOWED_LOGO_MIME_TYPES,
  EXTENSION_TO_MIME,
  LOGO_FILE_EXTENSIONS,
  MAX_LOGO_FILE_SIZE,
  getExtensionFromMimeType,
  getLogoDir,
  logoFileName,
} from "../../server/lib/logoStorage";

const originalLogoDir = process.env.LOGO_STORAGE_DIRECTORY;
const originalStorageDir = process.env.STORAGE_DIRECTORY;

test.afterEach(() => {
  if (originalLogoDir === undefined) {
    delete process.env.LOGO_STORAGE_DIRECTORY;
  } else {
    process.env.LOGO_STORAGE_DIRECTORY = originalLogoDir;
  }
  if (originalStorageDir === undefined) {
    delete process.env.STORAGE_DIRECTORY;
  } else {
    process.env.STORAGE_DIRECTORY = originalStorageDir;
  }
});

test("getLogoDir prefers LOGO_STORAGE_DIRECTORY over STORAGE_DIRECTORY and cwd", () => {
  process.env.LOGO_STORAGE_DIRECTORY = "/tmp/logos-explicit";
  process.env.STORAGE_DIRECTORY = "/tmp/storage-root";
  expect(getLogoDir()).toBe("/tmp/logos-explicit");
});

test("getLogoDir falls back to STORAGE_DIRECTORY/images when unset", () => {
  delete process.env.LOGO_STORAGE_DIRECTORY;
  process.env.STORAGE_DIRECTORY = "/tmp/storage-root";
  expect(getLogoDir()).toBe(path.join("/tmp/storage-root", "images"));
});

test("getLogoDir falls back to public/images under cwd when nothing is set", () => {
  delete process.env.LOGO_STORAGE_DIRECTORY;
  delete process.env.STORAGE_DIRECTORY;
  expect(getLogoDir()).toBe(path.join(process.cwd(), "public", "images"));
});

test("getExtensionFromMimeType maps every allowed MIME type", () => {
  expect(getExtensionFromMimeType("image/png")).toBe("png");
  expect(getExtensionFromMimeType("image/jpeg")).toBe("jpg");
  expect(getExtensionFromMimeType("image/jpg")).toBe("jpg");
  expect(getExtensionFromMimeType("image/svg+xml")).toBe("svg");
  expect(getExtensionFromMimeType("image/webp")).toBe("webp");
});

test("getExtensionFromMimeType defaults to png for unknown types", () => {
  expect(getExtensionFromMimeType("application/pdf")).toBe("png");
});

test("EXTENSION_TO_MIME round-trips every allowed MIME type's extension", () => {
  for (const mimeType of ALLOWED_LOGO_MIME_TYPES) {
    const extension = getExtensionFromMimeType(mimeType);
    expect(LOGO_FILE_EXTENSIONS).toContain(extension);
    expect(EXTENSION_TO_MIME[extension]).toBeTruthy();
  }
});

test("logoFileName composes the entity-prefixed filename", () => {
  expect(logoFileName("org", "12", "png")).toBe("org-12-logo.png");
  expect(logoFileName("project", "7", "svg")).toBe("project-7-logo.svg");
});

test("MAX_LOGO_FILE_SIZE matches the documented 5MB limit", () => {
  expect(MAX_LOGO_FILE_SIZE).toBe(5 * 1024 * 1024);
});
