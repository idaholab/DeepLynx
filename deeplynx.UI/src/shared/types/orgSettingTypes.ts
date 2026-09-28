// src/shared/types/orgSettingTypes.ts

export interface OrganizationLogo {
  logoUrl: string | null;
  logoFileName: string | null;
}

export interface UploadLogoRequest {
  organizationId: number;
  file: File;
}

export interface UploadLogoResponse {
  success: boolean;
  blobUrl: string;
  message: string;
}

export interface RemoveLogoRequest {
  organizationId: number;
}

export interface RemoveLogoResponse {
  success: boolean;
  message: string;
}

export interface FetchOrganizationLogoResponse {
  blobUrl: string | null;
  fileName?: string;
}

