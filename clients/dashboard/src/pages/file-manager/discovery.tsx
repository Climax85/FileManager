import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { discoverResources } from "@/api/authorization";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";

export function ResourceDiscoveryPage() {
  const [search, setSearch] = useState("");
  const [submitted, setSubmitted] = useState("");
  const [cursor, setCursor] = useState<string | null>(null);
  const result = useQuery({
    queryKey: ["authorization", "discovery", submitted, cursor],
    queryFn: () => discoverResources(submitted || undefined, cursor),
  });

  return (
    <div className="space-y-6">
      <Link to="/file-manager" className="text-sm text-[var(--color-primary)]">← File Manager</Link>
      <h1 className="font-display text-2xl font-semibold">Shared with me and search</h1>
      <form className="flex gap-2" onSubmit={(event) => { event.preventDefault(); setCursor(null); setSubmitted(search.trim()); }}>
        <Input aria-label="Search authorized resources" value={search} onChange={(event) => setSearch(event.target.value)} />
        <Button type="submit">Search</Button>
      </form>
      <Card>
        <CardHeader><CardTitle>{submitted ? `Results for ${submitted}` : "Shared with me"}</CardTitle></CardHeader>
        <CardContent className="space-y-3">
          {result.data?.items.length === 0 ? <CardDescription>No authorized resources found.</CardDescription> : null}
          <ul className="divide-y divide-[var(--color-border)]">
            {result.data?.items.map((item) => (
              <li key={`${item.resourceType}-${item.id}`} className="py-2">
                {item.resourceType === "Folder" ? <Link to={`/file-manager/folders/${item.id}`}>{item.name}</Link> : <span>{item.name}</span>}
                <span className="ml-2 text-xs text-[var(--color-muted-foreground)]">{item.resourceType}</span>
              </li>
            ))}
          </ul>
          {result.data?.nextCursor ? <Button variant="outline" onClick={() => setCursor(result.data!.nextCursor)}>Load more</Button> : null}
        </CardContent>
      </Card>
    </div>
  );
}
