import { ConfidentialityLevel, DocumentCategory, DocumentStatus, Role } from './enums';

export interface HrDocumentDto {
  id: string;
  name: string;
  category: DocumentCategory;
  confidentialityLevel: ConfidentialityLevel;
  allowedRoles: Role[];
  fileName: string;
  contentType: string;
  sizeBytes: number;
  uploadDate: string;
  uploadedBy: string;
  status: DocumentStatus;
  pageCount: number | null;
  chunkCount: number;
  errorMessage: string | null;
}

export interface UploadDocumentRequest {
  file: File;
  name: string;
  category: DocumentCategory;
  confidentialityLevel: ConfidentialityLevel;
  allowedRoles: Role[];
}

export interface DocumentChunkDto {
  chunkIndex: number;
  pageNumber: number | null;
  text: string;
}
