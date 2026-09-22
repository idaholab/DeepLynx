// server/routes/projectLogo.ts
//
// Express port of src/app/api/project/[projectId]/logo/route.ts and
// .../logo/file/route.ts — identical to orgLogo.ts except for the "project-"
// filename prefix and :projectId param name (see server/lib/logoStorage.ts).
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

export const projectLogoRouter = Router();

const PREFIX = "project";

/** POST /api/project/:projectId/logo — upload project logo */
projectLogoRouter.post(
  "/project/:projectId/logo",
  upload.single("file"),
  async (req, res) => {
    try {
      const { projectId } = req.params as { projectId: string };

      if (!projectId || isNaN(Number(projectId))) {
        return res.status(400).json({ success: false, message: "Invalid project ID" });
      }

      const file = req.file;
      if (!file) {
        return res.status(400).json({ success: false, message: "No file provided" });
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
      const fileName = logoFileName(PREFIX, projectId, extension);
      const logoDir = getLogoDir();
      await mkdir(logoDir, { recursive: true });
      const filePath = path.join(logoDir, fileName);

      for (const ext of LOGO_FILE_EXTENSIONS) {
        if (ext !== extension) {
          const oldFilePath = path.join(logoDir, logoFileName(PREFIX, projectId, ext));
          try {
            await unlink(oldFilePath);
          } catch {
            // File doesn't exist, ignore error
          }
        }
      }

      await writeFile(filePath, file.buffer);

      const logoUrl = `/api/project/${projectId}/logo/file`;

      return res
        .status(200)
        .json({ success: true, logoUrl, message: "Logo uploaded successfully" });
    } catch (error) {
      console.error("Error uploading project logo:", error);
      return res.status(500).json({
        success: false,
        message: error instanceof Error ? error.message : "Failed to upload logo",
      });
    }
  },
);

/** DELETE /api/project/:projectId/logo — remove project logo */
projectLogoRouter.delete("/project/:projectId/logo", async (req, res) => {
  try {
    const { projectId } = req.params;

    if (!projectId || isNaN(Number(projectId))) {
      return res.status(400).json({ success: false, message: "Invalid project ID" });
    }

    const logoDir = getLogoDir();
    let fileDeleted = false;

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, projectId, ext));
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
    console.error("Error removing project logo:", error);
    return res.status(500).json({
      success: false,
      message: error instanceof Error ? error.message : "Failed to remove logo",
    });
  }
});

/** GET /api/project/:projectId/logo — check if project logo exists */
projectLogoRouter.get("/project/:projectId/logo", async (req, res) => {
  try {
    const { projectId } = req.params;

    if (!projectId || isNaN(Number(projectId))) {
      return res.status(400).json({ exists: false, message: "Invalid project ID" });
    }

    const logoDir = getLogoDir();

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, projectId, ext));
      try {
        await access(filePath, constants.F_OK);
        return res
          .status(200)
          .json({ exists: true, logoUrl: `/api/project/${projectId}/logo/file` });
      } catch {
        continue;
      }
    }

    return res.status(200).json({ exists: false, logoUrl: null });
  } catch (error) {
    console.error("Error checking project logo:", error);
    return res.status(500).json({
      exists: false,
      message: error instanceof Error ? error.message : "Failed to check logo",
    });
  }
});

/** GET /api/project/:projectId/logo/file — serve project logo bytes */
projectLogoRouter.get("/project/:projectId/logo/file", async (req, res) => {
  try {
    const { projectId } = req.params;

    if (!projectId || isNaN(Number(projectId))) {
      return res.status(400).json({ message: "Invalid project ID" });
    }

    const logoDir = getLogoDir();

    for (const ext of LOGO_FILE_EXTENSIONS) {
      const filePath = path.join(logoDir, logoFileName(PREFIX, projectId, ext));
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
    console.error("Error serving project logo:", error);
    return res.status(500).json({
      message: error instanceof Error ? error.message : "Failed to serve logo",
    });
  }
});
