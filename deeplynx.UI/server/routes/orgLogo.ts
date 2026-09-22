// server/routes/orgLogo.ts
//
// Express port of src/app/api/organization/[organizationId]/logo/route.ts
// and .../logo/file/route.ts. Same validation, filename scheme, and response
// shapes; multipart parsing moves from Next's request.formData() to multer
// (memoryStorage), which hands us the same "buffer + mimetype + size" shape.
import { Router } from "express";
import multer from "multer";
import { access, readFile, unlink, writeFile, mkdir } from "fs/promises";
import { constants } from "fs";
import path from "path";
import {
  ALLOWED_LOGO_MIME_TYPES,
  EXTENSION_TO_MIME,
  LOGO_FILE_EXTENSIONS,
  MAX_LOGO_FILE_SIZE,
  getExtensionFromMimeType,
  getLogoDir,
  logoFileName,
} from "../lib/logoStorage";

const upload = multer({
  storage: multer.memoryStorage(),
  limits: { fileSize: MAX_LOGO_FILE_SIZE },
});

export const orgLogoRouter = Router();

const PREFIX = "org";

/** POST /api/organization/:organizationId/logo — upload organization logo */
orgLogoRouter.post(
  "/organization/:organizationId/logo",
  upload.single("file"),
  async (req, res) => {
    try {
      const { organizationId } = req.params as { organizationId: string };

      if (!organizationId || isNaN(Number(organizationId))) {
        return res
          .status(400)
          .json({ success: false, message: "Invalid organization ID" });
      }

      const file = req.file;
      if (!file) {
        return res
          .status(400)
          .json({ success: false, message: "No file provided" });
      }

      if (file.size > MAX_LOGO_FILE_SIZE) {
        return res.status(400).json({
          success: false,
          message: `File size exceeds maximum limit of ${MAX_LOGO_FILE_SIZE / 1024 / 1024}MB`,
        });
      }

      if (!ALLOWED_LOGO_MIME_TYPES.includes(file.mimetype)) {
        return res.status(400).json({
          success: false,
          message: "Invalid file type. Only PNG, JPG, SVG, and WebP are allowed.",
        });
      }

      const extension = getExtensionFromMimeType(file.mimetype);
      const fileName = logoFileName(PREFIX, organizationId, extension);
      const logoDir = getLogoDir();
      await mkdir(logoDir, { recursive: true });
      const filePath = path.join(logoDir, fileName);

      for (const ext of LOGO_FILE_EXTENSIONS) {
        if (ext !== extension) {
          const oldFilePath = path.join(
            logoDir,
            logoFileName(PREFIX, organizationId, ext),
          );
          try {
            await unlink(oldFilePath);
          } catch {
            // File doesn't exist, ignore error
          }
        }
      }

      await writeFile(filePath, file.buffer);

      const logoUrl = `/api/organization/${organizationId}/logo/file`;

      return res
        .status(200)
        .json({ success: true, logoUrl, message: "Logo uploaded successfully" });
    } catch (error) {
      console.error("Error uploading logo:", error);
      return res.status(500).json({
        success: false,
        message: error instanceof Error ? error.message : "Failed to upload logo",
      });
    }
  },
);

/** DELETE /api/organization/:organizationId/logo — remove organization logo */
orgLogoRouter.delete("/organization/:organizationId/logo", async (req, res) => {
  try {
    const { organizationId } = req.params;

    if (!organizationId || isNaN(Number(organizationId))) {
      return res
        .status(400)
        .json({ success: false, message: "Invalid organization ID" });
    }

    const logoDir = getLogoDir();
    let fileDeleted = false;

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, organizationId, ext));
      try {
        await unlink(filePath);
        fileDeleted = true;
      } catch {
        continue;
      }
    }

    if (!fileDeleted) {
      return res
        .status(404)
        .json({ success: false, message: "No logo file found to delete" });
    }

    return res.status(200).json({ success: true, message: "Logo removed successfully" });
  } catch (error) {
    console.error("Error removing logo:", error);
    return res.status(500).json({
      success: false,
      message: error instanceof Error ? error.message : "Failed to remove logo",
    });
  }
});

/** GET /api/organization/:organizationId/logo — check if organization logo exists */
orgLogoRouter.get("/organization/:organizationId/logo", async (req, res) => {
  try {
    const { organizationId } = req.params;

    if (!organizationId || isNaN(Number(organizationId))) {
      return res.status(400).json({ exists: false, message: "Invalid organization ID" });
    }

    const logoDir = getLogoDir();

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, organizationId, ext));
      try {
        await access(filePath, constants.F_OK);
        return res.status(200).json({
          exists: true,
          logoUrl: `/api/organization/${organizationId}/logo/file`,
        });
      } catch {
        continue;
      }
    }

    return res.status(200).json({ exists: false, logoUrl: null });
  } catch (error) {
    console.error("Error checking logo:", error);
    return res.status(500).json({
      exists: false,
      message: error instanceof Error ? error.message : "Failed to check logo",
    });
  }
});

/** GET /api/organization/:organizationId/logo/file — serve organization logo bytes */
orgLogoRouter.get("/organization/:organizationId/logo/file", async (req, res) => {
  try {
    const { organizationId } = req.params;

    if (!organizationId || isNaN(Number(organizationId))) {
      return res.status(400).json({ message: "Invalid organization ID" });
    }

    const logoDir = getLogoDir();

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, organizationId, ext));
      try {
        await access(filePath, constants.F_OK);
        const buffer = await readFile(filePath);
        res.set("Content-Type", EXTENSION_TO_MIME[ext] ?? "application/octet-stream");
        res.set("Cache-Control", "public, max-age=3600");
        return res.status(200).send(buffer);
      } catch {
        continue;
      }
    }

    return res.status(404).json({ message: "Logo not found" });
  } catch (error) {
    console.error("Error serving organization logo:", error);
    return res.status(500).json({
      message: error instanceof Error ? error.message : "Failed to serve logo",
    });
  }
});
