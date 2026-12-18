# Authentication and permissions

This branch implements the backend API and SQL Server Identity schema. React login, enrollment and administration screens are a separate step. Production and legacy Membership data are not connected or migrated by this implementation.

## Confirmed behavior

- Username/password and CAPTCHA are required for sign-in. Customer accounts are created only by a SuperAdmin; there is no public registration.
- Google reCAPTCHA v3 verifies the `login` action, allowed hostname, timestamp and score (default 0.5). Failure never bypasses CAPTCHA. SuperAdmin can select the internal, single-use, two-minute image CAPTCHA during outages.
- Users optionally enable SMS or authenticator-app TOTP, including Google Authenticator. No application session is issued before the required second factor succeeds. Ten one-time recovery codes are returned on enrollment.
- SuperAdmin can suspend enforcement globally or for an individual, including themselves, for a specified duration or indefinitely until manual resumption. Enrollment is retained. Password-only sessions obtained during suspension are rejected after enforcement resumes.
- First name, last name and mobile are mandatory; email, landline and address are optional. Mobile numbers are normalized before validation and protected by a unique database index (for example Iranian `09…`, `0098…` and `+98…` equivalents).
- SuperAdmin has all known permissions. Operator defaults are `invoices.create`, `payments.record`, `products.create`, `products.view`, `customer-accounts.view`. SuperAdmin can replace an operator's explicit grants/denials. Customer accounts cannot acquire staff permissions through overrides.
- Security administration requires the administrator's current password and an audit reason. Account lockout, request throttling, challenge expiry and bounded attempts apply. Security changes are audited.

## Deployment configuration

Use HTTPS and serve the future React panels on the same origin. All cookies are Secure and HttpOnly; the session uses SameSite=Lax. Unsafe HTTP methods require antiforgery validation. No permissive CORS configuration is provided.

`appsettings.json` contains non-secret defaults and blank credentials. Supply these values using the deployment secret store/environment, never Git:

- `ConnectionStrings__TaheriShop`: a new application's SQL Server connection string, not the legacy production database.
- `Sms__Kavenegar__ApiKey` and `Sms__Kavenegar__VerificationTemplate`: Kavenegar key and approved verification template.
- `Captcha__SiteKey` and `Captcha__SecretKey`.
- `Captcha__AllowedHostnames__0` (and further numeric entries) and optionally `Captcha__MinimumScore`.
- `DataProtection__KeyRingPath`: persistent, access-controlled key storage shared across application replicas. Protect the key ring at rest through deployment storage security; cookie sessions and pending protected challenges depend on these keys.

The configured provider is `Sms:Provider=Kavenegar`. `ISmsSender` is an application contract; the provider adapter, settings and registration live in infrastructure. Another provider requires a new adapter/registration, without domain changes. Kavenegar uses the official verification-template endpoint; API acceptance is not a delivery guarantee. HTTP client URL logging is disabled because Kavenegar puts credentials in its URL. No real SMS or Google credentials were used in automated tests.

An operator with server configuration access can set `Captcha:ForceInternalImage=true` as an explicit emergency override if Google is unreachable and no administrator is signed in. Restart/reload according to deployment configuration, and clear the override after recovery. This is a server operation, not an automatic fallback. Keep a second SuperAdmin account and offline recovery codes for authentication emergencies. There is no unauthenticated endpoint to disable two-factor authentication.

## Schema and initial administrator

Review the migration before applying it to the new application's database. Applying migrations is an explicit deployment step, never automatic on startup:

```bash
dotnet ef database update --project src/infrastructure/TaheriShop.Persistence.EF --startup-project src/api/TaheriShop.WebApi --context IdentityDataContext
```

Supply `BootstrapAdmin__UserName`, `BootstrapAdmin__Password`, `BootstrapAdmin__FirstName`, `BootstrapAdmin__LastName`, `BootstrapAdmin__MobileNumber` and optionally `BootstrapAdmin__Email` through temporary secrets/environment, then run:

```bash
dotnet run --project src/api/TaheriShop.WebApi -- --bootstrap-admin
```

This CLI-only operation refuses to create another initial administrator when a SuperAdmin already exists. Remove the bootstrap secrets after use. Further users, including additional administrators, are created through authenticated SuperAdmin endpoints.

Legacy financial identities and Membership credentials need a separately reviewed migration. Missing/duplicate mobile numbers must be reconciled before import; do not invent customer details or merge financial accounts to satisfy the unique constraint.

## Browser protocol

1. GET `/api/auth/antiforgery`, retain its cookie and send the returned request token in `X-CSRF-TOKEN` on every POST/PUT/DELETE. Fetch a fresh token after sign-in/sign-out changes identity.
2. GET `/api/auth/captcha`; execute Google v3 with action `login`, or display the internal PNG and collect its answer according to the response.
3. POST `/api/auth/login` with `userName`, `password`, and `captcha` (`token` for Google, or `challengeId`/`answer` for internal). A two-factor response returns a challenge identifier without an application session.
4. POST `/api/auth/two-factor` with `challengeId` and `code`. Recovery login sets `useRecoveryCode=true` on both login and completion; it does not depend on SMS availability, but still requires password and CAPTCHA.
5. GET `/api/auth/me` for the profile, roles, effective permissions and enrollment state. POST `/api/auth/logout` ends the session.

Responses containing authentication/security data are not cacheable. Verification service failures return HTTP 503; throttling returns 429. Internal CAPTCHA attempts consume the challenge even for an incorrect answer. SMS challenges are tied to the user, purpose and security stamp, have a cooldown and bounded attempts, and cannot be reused.

## Endpoint groups

- `/api/security/two-factor/authenticator/setup` (POST): password required; returns setup key and otpauth URI when not enrolled.
- `/api/security/two-factor/authenticator/enable` (POST): password and valid app code required.
- `/api/security/two-factor/sms/send` (POST): password and purpose `EnableSms` or `DisableTwoFactor` required.
- `/api/security/two-factor/sms/enable` (POST): enrollment challenge/code required.
- `/api/security/two-factor/disable` (POST): password and current factor/recovery proof required.
- `/api/admin/users` (GET/POST): SuperAdmin paged list and account creation. POST includes `userName`, `password`, `role` and `profile`.
- `/api/admin/users/{userId}/permissions` (GET/PUT): catalog and replacement set of operator overrides. PUT includes `password`, `reason`, `overrides` (permission-to-boolean map).
- `/api/admin/users/{userId}/two-factor-suspension` (PUT): individual enforcement suspension.
- `/api/admin/security` (GET), `/api/admin/security/captcha` (PUT), `/api/admin/security/two-factor-suspension` (PUT), `/api/admin/security/audit` (GET): global security controls and paged audit history.

Suspension requests include `password`, `reason`, `untilUtc` and `indefinitely`: a future UTC `untilUtc` with `indefinitely=false` expires automatically; null `untilUtc` with `indefinitely=true` suspends until manual resumption; null `untilUtc` with `indefinitely=false` resumes enforcement. Timed and indefinite modes cannot be combined. CAPTCHA changes include `password`, `reason`, `provider` (`GoogleRecaptcha` or `InternalImage`).

Permission policies are ready for subsequent invoice/product/payment endpoints; those business endpoints are not implemented by this authentication branch.

## Verification

The suite covers profile validation, number normalization, permission overrides, Kavenegar response handling, real HTTP cookie/CSRF flows, CAPTCHA failures/outages, TOTP and SMS enrollment/login, lockout, expired/replayed challenges, recovery codes, and timed/manual two-factor suspension. HTTP integration tests use an isolated SQLite database and fake external services/clock; SQL Server migration checks are separate. No test sends real SMS or modifies legacy financial data.

The initial migration was applied twice using its idempotent SQL script on a separate local SQL Server 2025 database: 13 tables were present and the unique mobile index was verified. The legacy recovery database was not changed. All 81 automated tests passed.
