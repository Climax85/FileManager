import { apiFetch } from "@/lib/api-client";

export type OrganizationFolder = {
  id: string;
  organizationId: string;
  name: string;
  isRoot: boolean;
  createdAt: string;
  authorizationToken: string;
  parentId?: string | null;
  canEdit?: boolean;
  canManage?: boolean;
};

export function getOrganizationRoot(authorizationToken?: string): Promise<OrganizationFolder> {
  return apiFetch<OrganizationFolder>("/api/v1/authorization/organization/root", {
    headers: authorizationToken ? { "X-Authz-Token": authorizationToken } : undefined,
  });
}

export function openOrganizationFolder(folderId: string, authorizationToken?: string): Promise<OrganizationFolder> {
  return apiFetch<OrganizationFolder>(`/api/v1/authorization/folders/${encodeURIComponent(folderId)}`, {
    headers: authorizationToken ? { "X-Authz-Token": authorizationToken } : undefined,
  });
}

export type TrashItem = {
  resourceType: "File" | "Folder";
  id: string;
  name: string;
  parentFolderId?: string | null;
  deletedOnUtc: string;
  sizeBytes?: number | null;
};

export type TrashPage = {
  items: TrashItem[];
  pageNumber: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

export function deleteOrganizationFolder(folderId: string): Promise<void> {
  return apiFetch<void>(`/api/v1/authorization/folders/${encodeURIComponent(folderId)}`, { method: "DELETE" });
}

export function restoreOrganizationFolder(folderId: string): Promise<void> {
  return apiFetch<void>(`/api/v1/authorization/folders/${encodeURIComponent(folderId)}/restore`, { method: "POST" });
}

export function listOrganizationTrash(pageNumber = 1, pageSize = 100): Promise<TrashPage> {
  return apiFetch<TrashPage>(`/api/v1/authorization/trash?pageNumber=${pageNumber}&pageSize=${pageSize}`);
}

export function getTrashRetention(): Promise<{ retentionDays: number }> {
  return apiFetch<{ retentionDays: number }>("/api/v1/authorization/organization/trash-retention");
}

export function updateTrashRetention(retentionDays: number): Promise<{ retentionDays: number }> {
  return apiFetch<{ retentionDays: number }>("/api/v1/authorization/organization/trash-retention", {
    method: "PUT",
    body: JSON.stringify({ retentionDays }),
  });
}

export function purgeExpiredTrash(): Promise<{ purgedFiles: number; purgedFolders: number }> {
  return apiFetch<{ purgedFiles: number; purgedFolders: number }>("/api/v1/authorization/trash/purge", { method: "POST" });
}
