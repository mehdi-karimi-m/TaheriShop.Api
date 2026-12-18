# React authentication panels

## Scope

The Persian RTL React SPA lives in `src/web/TaheriShop.Panel` and is served below `/panel/` by the ASP.NET Core API on the same origin. It contains:

- Username/password sign-in with internal image CAPTCHA or Google reCAPTCHA v3.
- SMS, authenticator and recovery-code sign-in, with no authenticated panel before challenge completion.
- Profile display, authenticator setup with a locally generated QR, SMS enrollment, recovery-code download and protected two-factor deactivation.
- SuperAdmin user creation/listing, operator permission overrides, individual/global timed or indefinite suspension, CAPTCHA selection and audit history.
- Responsive olive-green branding, local Persian font files, right-to-left layout, independently right-aligned table cells, and accessible form labels.

Only SuperAdmin sees administration navigation; direct route guards are additional UI protection. API authorization remains the authority. Customer profile editing, account balances and financial statements are covered in [customer-accounts.md](customer-accounts.md). Invoice/product workflows and legacy migration remain separate steps. No financial values are fabricated.

## Build and run

Use Node.js 22.12+ (tested with Node.js 24) and npm. From the repository root:

```bash
npm ci --prefix src/web/TaheriShop.Panel
npm run build --prefix src/web/TaheriShop.Panel
dotnet run --project src/api/TaheriShop.WebApi --launch-profile https
```

Configure the new application's database and initial administrator as described in [authentication.md](authentication.md). Browse `https://localhost:7163/panel/`. Build output goes directly into the API's ignored `wwwroot/panel` directory. Run the frontend build **before** `dotnet publish`, so the Web SDK includes the built files. Committing compiled output is not required.

```bash
npm ci --prefix src/web/TaheriShop.Panel
npm run build --prefix src/web/TaheriShop.Panel
dotnet publish src/api/TaheriShop.WebApi --configuration Release --output /tmp/taherishop-publish
```

The production server serves the SPA only under `/panel`; unknown `/api` endpoints keep HTTP 404. Deep panel links work on reload. Panel responses carry `X-Robots-Tag: noindex, nofollow`; no public storefront routes are taken over by the SPA.

### Development hot reload

For Vite hot reload, supply `PANEL_TLS_CERT` and `PANEL_TLS_KEY` paths to a locally trusted development certificate, then run:

```bash
PANEL_API_URL=https://localhost:7163 npm run dev --prefix src/web/TaheriShop.Panel
```

Open `https://127.0.0.1:5173/panel/` with a certificate valid for that address. The development proxy forwards `/api` to the backend. `PANEL_ALLOW_SELF_SIGNED=true` explicitly permits a self-signed backend certificate for local development only. Prefer a trusted local CA. Plain HTTP Vite is suitable for the mocked UI tests, not real secure-cookie authentication. There is no production TLS bypass.

## Security and external configuration

- Credentials, TOTP keys and recovery codes remain in component memory. No tokens or profiles are stored in browser localStorage/sessionStorage. Explicitly downloading recovery codes is the user's action.
- Every mutation obtains a fresh antiforgery token and sends it with same-origin cookies. Google tokens are requested on submit and sent immediately for server verification.
- Google script load/verification failure never changes the CAPTCHA provider or skips verification. The UI provides a recovery-code option when SMS is unavailable; password and CAPTCHA remain mandatory.
- Security administration requires a password and reason. Timed suspension uses the shared Persian date/time picker in Asia/Tehran and serializes the Gregorian UTC equivalent; the device timezone has no effect. Resume and indefinite modes send the backend's distinct contracts.
- Google and Kavenegar secrets remain server settings. Only the public reCAPTCHA site key reaches the browser. The QR image is generated locally, without an external QR service.
- Live verification requires configured Google v3 keys and a Kavenegar approved template. These providers are mocked in browser tests and must be checked with deployment credentials in staging.

## Tests

```bash
npm test --prefix src/web/TaheriShop.Panel
```

Playwright uses installed Google Chrome (`channel: chrome`), starts Vite on loopback, and intercepts only test-page requests with synthetic accounts. Install Chrome on the test runner or adjust the explicit browser channel after reviewing the runner configuration. Fixtures are in the test directory and never included in the application bundle. The tests cover sign-in, CAPTCHA outage/failure, MFA/recovery, CSRF headers, role guards, user creation, permission overrides, suspension contracts, enrollment/download and mobile RTL navigation. This is not a substitute for testing the deployed frontend and API together with real provider configuration.

## References

- [React SPA build guidance](https://react.dev/learn/build-a-react-app-from-scratch)
- [Vite development server and proxy](https://vite.dev/config/server-options)
- [Google reCAPTCHA v3 execution and token lifetime](https://developers.google.com/recaptcha/docs/v3)

## Verification for this change

The production frontend build, 14 Chrome browser tests, 88 .NET tests, both formatting checks and the ASP.NET Core publish step passed. The published output includes the panel HTML, JavaScript/CSS, local font files and font license. Desktop login/profile and mobile navigation were visually inspected with synthetic users. Seven HTTP hosting tests verify deep links, no-index/no-store headers and preserved 404 responses without requiring a frontend build in the .NET test fixture.
