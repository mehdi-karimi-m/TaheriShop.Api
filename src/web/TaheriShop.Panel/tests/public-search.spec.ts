import { test, expect } from "@playwright/test";
import { fileURLToPath } from "node:url";

test("public catalog suggestions allow keyboard selection without loading the React panel", async ({
  page,
}) => {
  await page.route("**/products", (route) =>
    route.fulfill({
      contentType: "text/html; charset=utf-8",
      body: '<html lang="fa" dir="rtl"><form><label for="search">جستجوی محصول</label><input id="search" data-product-suggestions><button>جستجو</button></form></html>',
    }),
  );
  await page.route("**/api/suggestions/products?**", (route) =>
    route.fulfill({
      json: [{ id: "21", label: "عطر آزمایشی", url: "/products/21/demo" }],
    }),
  );
  await page.route("**/products/21/demo", (route) =>
    route.fulfill({
      contentType: "text/html; charset=utf-8",
      body: "<h1>محصول آزمایشی</h1>",
    }),
  );
  await page.goto("http://127.0.0.1:5173/products");
  await page.addScriptTag({
    path: fileURLToPath(
      new URL(
        "../../../api/TaheriShop.WebApi/wwwroot/search-suggestions.js",
        import.meta.url,
      ),
    ),
  });
  const search = page.getByLabel("جستجوی محصول", { exact: true });
  await search.fill("عطر");
  await expect(page.getByRole("option", { name: "عطر آزمایشی" })).toBeVisible();
  await search.press("ArrowDown");
  await search.press("Enter");
  await expect(page).toHaveURL(/\/products\/21\/demo$/);
});
