# Public information migrated from the live shop

The server-rendered information pages preserve the existing shop's public content, retrieved on 2026-12-27:

- `/about` from http://www.taherishop.com/aboutus.aspx
- `/contact` from http://www.taherishop.com/contactus.aspx (the published phone and email)
- `/perfume-guide` from http://www.taherishop.com/perfumeinfo.aspx
- `/terms` from http://www.taherishop.com/terms.aspx

The wording and policies are retained; headings, layout and whitespace are adapted for the Persian RTL design. The guide's first heading spells out its number to start in Persian. The legacy contact form is not migrated: this change publishes contact information, with working telephone/email links, and does not add a message-delivery backend or a nonfunctional form. No physical address or other contact channel has been invented.

Each page has a title, description and canonical URL using `Catalog:PublicBaseUrl`. Shared navigation and the sitemap include the pages. The four original `.aspx` URLs permanently redirect to their replacements so existing links continue to work after the domain cutover. No database changes or financial data migration are involved.
