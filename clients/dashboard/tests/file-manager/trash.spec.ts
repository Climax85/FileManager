import { expect, test, type Page } from "@playwright/test";
import { mockJsonResponse, mockProblemDetails } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";

const FOLDER = {
  resourceType: "Folder",
  id: "019b2a6d-7a4c-7b2d-8e3f-123456789abd",
  name: "Projects",
  parentFolderId: "019b2a6d-7a4c-7b2d-8e3f-123456789abc",
  deletedOnUtc: "2026-11-23T12:00:00Z",
  sizeBytes: null,
};
const FILE = {
  resourceType: "File",
  id: "019b2a6d-7a4c-7b2d-8e3f-123456789abe",
  name: "Roadmap.txt",
  parentFolderId: FOLDER.id,
  deletedOnUtc: "2026-11-23T12:01:00Z",
  sizeBytes: 128,
};

function trashPage(items = [FOLDER, FILE]) {
  return { items, pageNumber: 1, pageSize: 100, totalCount: items.length, totalPages: 1 };
}

async function mockTrash(page: Page) {
  await mockJsonResponse(page, "**/api/v1/authorization/trash?*", trashPage());
  await mockJsonResponse(page, "**/api/v1/authorization/organization/trash-retention", { retentionDays: 30 });
}

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
});

test("trash restores files and folders through their resource lifecycle APIs", async ({ page }) => {
  await mockTrash(page);
  const restoreRequests: string[] = [];
  await page.route(`**/api/v1/authorization/folders/${FOLDER.id}/restore`, async (route) => {
    restoreRequests.push(`${route.request().method()} folder`);
    await route.fulfill({ status: 204 });
  });
  await page.route(`**/api/v1/files/${FILE.id}/restore`, async (route) => {
    restoreRequests.push(`${route.request().method()} file`);
    await route.fulfill({ status: 204 });
  });

  await page.goto("/file-manager/trash");
  await expect(page.getByText("Projects", { exact: true })).toBeVisible();
  await expect(page.getByText("Roadmap.txt", { exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Restore Projects" }).click();
  await page.getByRole("button", { name: "Restore Roadmap.txt" }).click();

  await expect.poll(() => restoreRequests).toEqual(["POST folder", "POST file"]);
});

test("shortening retention saves configuration without calling purge", async ({ page }) => {
  await mockTrash(page);
  let purged = false;
  await page.route("**/api/v1/authorization/trash/purge", async (route) => {
    purged = true;
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ purgedFiles: 0, purgedFolders: 0 }) });
  });
  await page.route("**/api/v1/authorization/organization/trash-retention", async (route) => {
    if (route.request().method() === "PUT") {
      await route.fulfill({ status: 200, contentType: "application/json", body: route.request().postData() });
      return;
    }
    await route.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ retentionDays: 30 }) });
  });

  await page.goto("/file-manager/trash");
  await page.getByLabel("Retention days").fill("1");
  await page.getByRole("button", { name: "Save retention" }).click();

  await expect(page.getByText("Retention updated. Existing trash was not purged.")).toBeVisible();
  expect(purged).toBe(false);
  await expect(page.getByText("Projects", { exact: true })).toBeVisible();
});

test("explicit purge requires confirmation and reports the outcome", async ({ page }) => {
  await mockTrash(page);
  await mockJsonResponse(page, "**/api/v1/authorization/trash/purge", { purgedFiles: 1, purgedFolders: 1 });
  page.on("dialog", (dialog) => dialog.accept());

  await page.goto("/file-manager/trash");
  await page.getByRole("button", { name: "Purge expired" }).click();

  await expect(page.getByText("Purged 1 files and 1 folders.")).toBeVisible();
});

test("server role denials remain visible instead of reporting success", async ({ page }) => {
  await mockTrash(page);
  await mockProblemDetails(page, "**/api/v1/authorization/organization/trash-retention", 403, {
    title: "Forbidden",
    detail: "Organization administrator access with MFA is required.",
  });
  await mockProblemDetails(page, `**/api/v1/authorization/folders/${FOLDER.id}/restore`, 404, {
    title: "Not found",
    detail: "folder not found",
  });

  await page.goto("/file-manager/trash");
  await page.getByRole("button", { name: "Save retention" }).click();
  await expect(page.getByRole("alert").filter({ hasText: "Organization administrator access with MFA is required." })).toBeVisible();
  await page.getByRole("button", { name: "Restore Projects" }).click();
  await expect(page.getByRole("alert").filter({ hasText: "folder not found" })).toBeVisible();
});

test("only managers are offered folder deletion", async ({ page }) => {
  const folder = {
    id: FOLDER.id,
    organizationId: "acme",
    name: "Projects",
    isRoot: false,
    parentId: FOLDER.parentFolderId,
    createdAt: "2026-11-23T12:00:00Z",
    authorizationToken: "zed-projects",
    canEdit: true,
    canManage: false,
  };
  await mockJsonResponse(page, `**/api/v1/authorization/folders/${FOLDER.id}`, folder);
  await page.goto(`/file-manager/folders/${FOLDER.id}`);
  await expect(page.getByRole("button", { name: "Delete folder" })).toHaveCount(0);

  await page.unroute(`**/api/v1/authorization/folders/${FOLDER.id}`);
  await mockJsonResponse(page, `**/api/v1/authorization/folders/${FOLDER.id}`, { ...folder, canManage: true });
  await page.reload();
  await expect(page.getByRole("button", { name: "Delete folder" })).toBeVisible();
});
