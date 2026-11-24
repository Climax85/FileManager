import { apiFetch } from "@/lib/api-client";

export type OrganizationFolder = {
  id: string;
  organizationId: string;
  name: string;
  isRoot: boolean;
  createdAt: string;
  authorizationToken: string;
  parentId?: string | null;
  canEdit: boolean;
  canManage?: boolean;
};

export type FolderChildrenPage = {
  items: OrganizationFolder[];
  nextCursor: string | null;
  authorizationToken: string;
};

function authorizationHeaders(token?: string) {
  return token ? { "X-Authz-Token": token } : undefined;
}

export function getOrganizationRoot(authorizationToken?: string): Promise<OrganizationFolder> {
  return apiFetch<OrganizationFolder>("/api/v1/authorization/organization/root", {
    headers: authorizationHeaders(authorizationToken),
  });
}

export function openOrganizationFolder(folderId: string, authorizationToken?: string): Promise<OrganizationFolder> {
  return apiFetch<OrganizationFolder>(`/api/v1/authorization/folders/${encodeURIComponent(folderId)}`, {
    headers: authorizationHeaders(authorizationToken),
  });
}

export function listFolderChildren(folderId: string, pageSize = 50, cursor?: string | null, authorizationToken?: string) {
  const query = new URLSearchParams({ pageSize: String(pageSize) });
  if (cursor) query.set("cursor", cursor);
  return apiFetch<FolderChildrenPage>(
    `/api/v1/authorization/folders/${encodeURIComponent(folderId)}/children?${query}`,
    { headers: authorizationHeaders(authorizationToken) },
  );
}

export function createFolder(input: { parentId: string; name: string; authorizationToken?: string }) {
  return apiFetch<OrganizationFolder>("/api/v1/authorization/folders", {
    method: "POST",
    headers: authorizationHeaders(input.authorizationToken),
    body: JSON.stringify(input),
  });
}

export function renameFolder(input: { folderId: string; name: string; authorizationToken?: string }) {
  return apiFetch<OrganizationFolder>(`/api/v1/authorization/folders/${encodeURIComponent(input.folderId)}`, {
    method: "PATCH",
    headers: authorizationHeaders(input.authorizationToken),
    body: JSON.stringify({ name: input.name, authorizationToken: input.authorizationToken }),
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

export type MoveResourceResult = {
  resourceType: "Folder" | "File";
  resourceId: string;
  parentFolderId: string;
  operationId: string;
  synchronizationStatus: "Pending" | "Confirmed";
  authorizationToken: string;
};

export function moveResource(
  resourceType: "Folder" | "File",
  resourceId: string,
  destinationFolderId: string,
  authorizationToken: string,
): Promise<MoveResourceResult> {
  return apiFetch<MoveResourceResult>(
    `/api/v1/authorization/resources/${resourceType}/${encodeURIComponent(resourceId)}/move`,
    {
      method: "POST",
      headers: { "X-Authz-Token": authorizationToken },
      body: JSON.stringify({ destinationFolderId }),
    },
  );
}

export type DiscoveredResource = {
  resourceType: "Folder" | "File";
  id: string;
  name: string;
  parentId: string | null;
  createdAt: string;
};

export type DiscoveredResourcePage = {
  items: DiscoveredResource[];
  nextCursor: string | null;
  authorizationToken: string;
};

export function discoverResources(search?: string, cursor?: string | null) {
  const query = new URLSearchParams({ pageSize: "50" });
  if (cursor) query.set("cursor", cursor);
  if (search) query.set("query", search);
  const path = search ? "/api/v1/authorization/search" : "/api/v1/authorization/shared-with-me";
  return apiFetch<DiscoveredResourcePage>(`${path}?${query}`);
}
