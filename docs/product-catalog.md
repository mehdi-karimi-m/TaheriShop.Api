# Products, public catalog and installment price quotations

This slice adds product administration and a public, server-rendered Razor catalog. Administration and customer account screens remain the React SPA under `/panel/`. It does not create invoices, payment schedules, checkout or online payments, and does not import or modify legacy data.

## Product workflow

Staff with `products.create` can create products. `products.edit` controls editing; `products.view` controls the administrative directory. Products contain a name, stable ID, readable unique slug, plain-text description, visible searchable tags, whole-rial cash price, independent optional weekly/monthly increases, ordered uploaded photographs and HTTPS video links. A product belongs to one or more categories. Categories support multiple levels; reparenting cannot introduce a cycle. Filtering a parent includes products assigned to descendants.

Products default to draft in the editor. Published products appear in the public directory, category pages and sitemap. Unpublishing preserves the database records. There is deliberately no destructive product/category deletion endpoint. Changing a product slug redirects its old ID/slug URL permanently to the current URL. The first photograph is the cover; staff can reorder photographs and supply alternative text. Video links open the supplied external page rather than embedding arbitrary third-party HTML.

## Agreed price rules

All money is IRR. Cash inputs are nonnegative whole rials, at most 20 digits. Percentages are nonnegative decimal strings with at most 20 integer and eight fractional digits; excess precision is rejected, never silently rounded. Monetary values and database identifiers cross the API as strings to preserve values above JavaScript's safe integer limit.

For **each period independently**, resolve the first non-null percentage:

1. Customer and product combination.
2. Customer, applying to all products.
3. Product.
4. General catalog setting.

An empty percentage inherits the next level. An explicit `0` overrides it with no increase. If no level specifies a percentage, that quotation is unavailable; no default interest rate is invented. Staff enter customer-specific percentages manually; there is no automated assessment of payment behavior.

Monthly total = cash price × (1 + monthly percentage × month count / 100).

Weekly total = cash price × (1 + weekly percentage / 100), independent of week count.

Round the **final total only**, to the nearest whole rial, with halves upward. Arithmetic uses exact integer fractions internally, including large amounts and small percentages. These are total-price quotations, not a division into individual payment amounts or due dates. A future invoice must snapshot the accepted cash price, percentage, period, count and final total instead of recalculating historical invoices from editable settings.

Customers choose at least one period, up to the configured maximum. Weekly and monthly maxima both start at four; only SuperAdmin changes these limits. Operators can edit general percentages, product percentages and customer/product overrides through `pricing.manage`. All three new permissions (`products.edit`, `categories.manage`, `pricing.manage`) are Operator defaults and remain individually revocable/grantable by SuperAdmin.

## Privacy and HTTP surfaces

- Public cash-only JSON: `GET /api/catalog/products`, `/products/{id}`, `/categories` beneath `/api/catalog`.
- Product authoring: `POST /api/catalog/products`, `PUT /api/catalog/products/{id}`. Administrative reads require `administration=true` and `products.view`.
- Categories: `POST /api/catalog/categories`, `PUT /api/catalog/categories/{id}` require `categories.manage`.
- Image upload: multipart `POST /api/catalog/images`, field `file`, requires product creation or editing permission and the existing CSRF header.
- General settings: authenticated `GET /api/catalog/pricing`; `PUT` requires `pricing.manage`. Ordinary customers receive count limits, not general percentage settings.
- Customer override maintenance: `GET`/`PUT /api/catalog/customer-pricing/{customerId}` requires `pricing.manage`. A bounded, minimal customer search for this task is `GET /api/catalog/pricing-customers?search=...`; it exposes no balances or statements.
- Quotations: authenticated `GET /api/catalog/products/{id}/quote?period=1&count=4` (weekly), or `period=2` (monthly). A Customer always uses the account linked to the signed-in identity. Supplying any `customerId` requires staff pricing permission, and customers cannot enumerate override records.

Public HTML and public JSON contain only cash prices. Signed-in visitors fetch quotations separately from non-cacheable authenticated endpoints. Staff can optionally quote for a selected customer. Unpublished products cannot be quoted or discovered publicly. Private override settings never enter HTML, JSON-LD or the sitemap.

Edits use concurrency versions; stale edits fail with HTTP 409. Price, product and category writes are audited, including prior values. Writes use the existing authentication, custom permission overrides and CSRF protection. Product/category membership changes and product audit records commit transactionally.

## Search and rendering

Public routes: `/products`, `/categories/{slug}`, `/products/{id}/{slug}`, `/sitemap.xml`, `/robots.txt`. Razor renders product names, descriptions, cash prices, image alternatives and category links into HTML. Pages provide titles, descriptions and canonical links; detail pages provide `Product`/`Offer` JSON-LD with **cash price in IRR only**. Search-result pages are noindex. Panel responses retain noindex/no-store behavior.

Tags serve on-site search and visible relevant product content. No `meta keywords` tag is emitted: [Google says it has no effect on indexing or ranking](https://developers.google.com/search/docs/crawling-indexing/special-tags). [Product structured data helps Google understand product details](https://developers.google.com/search/docs/specialty/ecommerce/share-your-product-data-with-google); rich appearance or indexing speed is not guaranteed. Availability, reviews and shipping claims are not fabricated.

Set `Catalog:PublicBaseUrl` to the canonical production HTTPS origin (default `https://taherishop.com`). Canonical URLs and sitemap entries use configuration, not the incoming Host header. Public fonts are bundled locally with their OFL license; no font CDN is required.

## Image storage and deployment

Image files default to `App_Data/catalog-images` under the API content root, outside the static web root and ignored by Git. Set `Catalog:ImageStoragePath` to a persistent absolute directory in production. Grant the application access only to that directory. **Back up and restore this directory together with the SQL database.** Database backups alone do not contain photographs. Deployments must preserve the configured directory.

JPEG, PNG and WebP signatures are accepted; SVG, scripts and arbitrary HTML are rejected. Default maximum file size is 10 MiB (`Catalog:MaximumImageBytes` can lower it; the endpoint's total multipart body ceiling is 11 MiB). Generated UUID storage names discard client file names and paths. Downloads set an explicit image content type and `nosniff`. Unattached/draft-only photographs require staff permission. Uploading and abandoning a form can leave an unattached file; keep it until a separate reviewed cleanup procedure is defined, rather than deleting potentially needed assets automatically.

Apply EF migration `20261218224526_ProductCatalog` after stopping older application instances and taking a verified backup. It adds catalog tables and seeds count limits with **unset** general percentages. It does not rewrite accounts or existing monetary history. Its SQL Server downgrade refuses to drop tables containing product/category/image/override data. Revert application code while retaining the additive schema, or restore a verified backup through a controlled recovery procedure.

## Validation

Domain tests cover simple monthly increases, one-time weekly increases, exact rounding, high-value arithmetic, zero overrides and precedence. HTTP integration tests exercise public/private separation, owner isolation, role restrictions, audited editing, stale versions, category-cycle rejection, ancestor filters, invalid precision, draft hiding, upload signature checks and missing rates. Chrome tests exercise staff forms, exact rial display, rates, customer-product overrides, permission restrictions and mobile RTL layout. Preview verification also exercises real SQL Server and real Razor rendering with synthetic local data only.
