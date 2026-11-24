import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { File, Folder, RotateCcw, Trash2 } from "lucide-react";
import { Link } from "react-router-dom";
import {
  getTrashRetention,
  listOrganizationTrash,
  purgeExpiredTrash,
  restoreOrganizationFolder,
  updateTrashRetention,
  type TrashItem,
} from "@/api/authorization";
import { restoreFile } from "@/api/files";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";

export function FileManagerTrashPage() {
  const queryClient = useQueryClient();
  const [retentionDays, setRetentionDays] = useState("30");
  const trashQuery = useQuery({
    queryKey: ["authorization", "trash"],
    queryFn: () => listOrganizationTrash(),
    retry: false,
  });
  const retentionQuery = useQuery({
    queryKey: ["authorization", "trash-retention"],
    queryFn: getTrashRetention,
    retry: false,
  });

  useEffect(() => {
    if (retentionQuery.data) setRetentionDays(String(retentionQuery.data.retentionDays));
  }, [retentionQuery.data]);

  const restoreMutation = useMutation({
    mutationFn: (item: TrashItem) => item.resourceType === "Folder" ? restoreOrganizationFolder(item.id) : restoreFile(item.id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["authorization", "trash"] });
      await queryClient.invalidateQueries({ queryKey: ["files"] });
    },
  });
  const retentionMutation = useMutation({
    mutationFn: (days: number) => updateTrashRetention(days),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["authorization", "trash-retention"] });
    },
  });
  const purgeMutation = useMutation({
    mutationFn: purgeExpiredTrash,
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["authorization", "trash"] });
    },
  });

  function saveRetention(event: React.FormEvent) {
    event.preventDefault();
    const days = Number(retentionDays);
    if (Number.isInteger(days) && days >= 1 && days <= 3650) retentionMutation.mutate(days);
  }

  return (
    <div className="space-y-6">
      <div>
        <Link to="/file-manager" className="text-sm text-[var(--color-primary)]">← File Manager</Link>
        <h1 className="mt-2 font-display text-2xl font-semibold">Trash</h1>
        <p className="text-sm text-[var(--color-muted-foreground)]">Restore deleted content with its sharing intact, or explicitly purge expired items.</p>
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Retention</CardTitle>
          <CardDescription>The default is 30 days. Shortening retention never deletes existing content automatically.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-3">
          <form className="flex flex-wrap items-end gap-3" onSubmit={saveRetention}>
            <label className="space-y-1 text-sm">
              <span className="block">Retention days</span>
              <Input
                aria-label="Retention days"
                type="number"
                min={1}
                max={3650}
                value={retentionDays}
                onChange={(event) => setRetentionDays(event.target.value)}
                className="w-36"
              />
            </label>
            <Button type="submit" disabled={retentionMutation.isPending}>Save retention</Button>
          </form>
          {retentionMutation.isSuccess ? <p role="status">Retention updated. Existing trash was not purged.</p> : null}
          {retentionMutation.isError ? <p role="alert">{retentionMutation.error.message}</p> : null}
          {retentionQuery.isError ? <p role="alert">{retentionQuery.error.message}</p> : null}
        </CardContent>
      </Card>

      <div className="flex items-center justify-between gap-4">
        <h2 className="text-lg font-semibold">Deleted content</h2>
        <Button
          variant="destructive"
          onClick={() => {
            if (window.confirm("Permanently purge every item whose retention period has expired?")) purgeMutation.mutate();
          }}
          disabled={purgeMutation.isPending}
        >
          <Trash2 className="size-4" /> Purge expired
        </Button>
      </div>
      {purgeMutation.isSuccess ? (
        <p role="status">Purged {purgeMutation.data.purgedFiles} files and {purgeMutation.data.purgedFolders} folders.</p>
      ) : null}
      {purgeMutation.isError ? <p role="alert">{purgeMutation.error.message}</p> : null}
      {restoreMutation.isError ? <p role="alert">{restoreMutation.error.message}</p> : null}

      {trashQuery.isPending ? <p>Loading trash…</p> : null}
      {trashQuery.isError ? <p role="alert">{trashQuery.error.message}</p> : null}
      {trashQuery.data?.items.length === 0 ? <p>Trash is empty.</p> : null}
      <div className="space-y-3">
        {trashQuery.data?.items.map((item) => (
          <Card key={`${item.resourceType}:${item.id}`}>
            <CardContent className="flex items-center justify-between gap-4 py-4">
              <div className="flex items-center gap-3">
                {item.resourceType === "Folder" ? <Folder className="size-5" /> : <File className="size-5" />}
                <div>
                  <p className="font-medium">{item.name}</p>
                  <p className="text-sm text-[var(--color-muted-foreground)]">{item.resourceType} · Deleted {new Date(item.deletedOnUtc).toLocaleString()}</p>
                </div>
              </div>
              <Button variant="outline" onClick={() => restoreMutation.mutate(item)} disabled={restoreMutation.isPending}>
                <RotateCcw className="size-4" /> Restore {item.name}
              </Button>
            </CardContent>
          </Card>
        ))}
      </div>
    </div>
  );
}
