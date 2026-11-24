import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { FolderOpen, Trash2 } from "lucide-react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { deleteOrganizationFolder, openOrganizationFolder } from "@/api/authorization";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";

export function OrganizationFolderPage() {
  const { folderId = "" } = useParams();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const folderQuery = useQuery({
    queryKey: ["authorization", "folders", folderId],
    queryFn: () => openOrganizationFolder(folderId),
    enabled: folderId.length > 0,
    retry: false,
  });
  const deleteMutation = useMutation({
    mutationFn: (id: string) => deleteOrganizationFolder(id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["authorization", "folders"] });
      const parentId = folderQuery.data?.parentId;
      await navigate(parentId ? `/file-manager/folders/${parentId}` : "/file-manager");
      await queryClient.invalidateQueries({ queryKey: ["authorization", "trash"] });
    },
  });

  return (
    <div className="space-y-6">
      <div className="flex items-center justify-between gap-4">
        <Link to="/file-manager" className="text-sm text-[var(--color-primary)]">← File Manager</Link>
        <Link to="/file-manager/trash" className="inline-flex items-center gap-2 text-sm text-[var(--color-primary)]"><Trash2 className="size-4" /> Trash</Link>
      </div>
      {folderQuery.isPending ? <p>Opening folder…</p> : null}
      {folderQuery.isError ? (
        <Card>
          <CardHeader><CardTitle>Folder unavailable</CardTitle></CardHeader>
          <CardContent><CardDescription>The folder does not exist or you do not have access.</CardDescription></CardContent>
        </Card>
      ) : null}
      {folderQuery.data ? (
        <div className="space-y-4">
          <div className="flex items-center justify-between gap-3">
            <div className="flex items-center gap-3">
              <FolderOpen className="size-6 text-[var(--color-primary)]" />
              <div>
                <h1 className="font-display text-2xl font-semibold">{folderQuery.data.name}</h1>
                {folderQuery.data.isRoot ? <p className="text-sm text-[var(--color-muted-foreground)]">Organization root folder</p> : null}
              </div>
            </div>
            {folderQuery.data.canManage && !folderQuery.data.isRoot ? (
              <Button variant="destructive" onClick={() => deleteMutation.mutate(folderId)} disabled={deleteMutation.isPending}>
                <Trash2 className="size-4" /> Delete folder
              </Button>
            ) : null}
          </div>
          {deleteMutation.isError ? <p role="alert">{deleteMutation.error.message}</p> : null}
          <Card>
            <CardHeader><CardTitle>Folder contents</CardTitle></CardHeader>
            <CardContent><CardDescription>This folder is open. Child folders and files will appear here.</CardDescription></CardContent>
          </Card>
        </div>
      ) : null}
    </div>
  );
}
