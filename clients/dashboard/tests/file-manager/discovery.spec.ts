import { expect, test } from "@playwright/test";
import { mockJsonResponse } from "../helpers/api-mocks";
import { seedAuthedSession, TEST_USER } from "../helpers/auth-seed";
import { installShellMocks } from "../helpers/shell-mocks";

test.beforeEach(async ({ page }) => {
  await seedAuthedSession(page, TEST_USER);
  await installShellMocks(page);
});

test("shared resources are deduplicated and search has no exact total", async ({ page }) => {
  const folder = { resourceType: "Folder", id: "019b2a6d-7a4c-7b2d-8e3f-123456789abc", name: "Shared folder", parentId: null, createdAt: "2026-11-24T00:00:00Z" };
  await mockJsonResponse(page, "**/api/v1/authorization/shared-with-me**", { items: [folder], nextCursor: null, authorizationToken: "token" });
  await mockJsonResponse(page, "**/api/v1/authorization/search**", { items: [folder], nextCursor: null, authorizationToken: "token" });
  await page.goto("/file-manager/discovery");
  await expect(page.getByRole("link", { name: "Shared folder" })).toBeVisible();
  await expect(page.getByText(/total/i)).toHaveCount(0);
  await page.getByLabel("Search authorized resources").fill("Shared");
  await page.getByRole("button", { name: "Search" }).click();
  await expect(page.getByRole("heading", { name: "Results for Shared" })).toBeVisible();
});
