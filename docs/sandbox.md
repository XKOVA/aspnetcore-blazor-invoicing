# Microsoft Entra ID and SQL Server Setup

This is a development integration for an isolated sandbox. Use synthetic preview for the no-account walkthrough. [Local SQL Server checks](compatibility.md) passed. Sandbox sign-in, signing and settlement remain unverified. A successful local test does not certify a live tenant.

## Register Microsoft Entra ID

1. Follow [Microsoft's test tenant guidance](https://learn.microsoft.com/en-us/entra/identity-platform/test-setup-environment). In a dedicated test directory, register a single-tenant **Web** application. Use separate applications for members and employees. Do not use a shared multitenant authority.
2. Register `https://localhost:7444/login/return` and `https://localhost:7444/action/return` as Web redirect URIs. The confidential backend exchanges the authorization code with S256 PKCE. Leave implicit grants disabled. Use your directory and application GUIDs and a short-lived server secret. Never enter a secret in a browser configuration file.
3. Read the directory's v2 OpenID metadata at `https://login.microsoftonline.com/{tenant-id}/v2.0/.well-known/openid-configuration`. The issuer must be directory-specific. Match the token, authorization and signing key endpoints with [Provider.cs](../src/Infrastructure/Provider.cs). Verify the ID token provides `auth_time` with `max_age`. Review [Microsoft's optional claims](https://learn.microsoft.com/en-us/entra/identity-platform/optional-claims-reference) if needed.
4. Use two distinct test users. Bind the verified issuer, tenant, audience and exact subject. The action callback must match the original subject and meet every requested assurance requirement. If your directory cannot provide the required ACR or AMR evidence, stop at the affected step. Keep the policy intact.

## Register XKOVA

1. In [Console](https://console.xkova.com), select your dedicated sandbox workspace. Check `byo_oidc` eligibility and complete owner security setup. Use **Team → Roles** and **Settings → API Keys** to create an expiring test credential. Inspect the preview against the [customer reference](https://docs.xkova.com/reference.html). Allow the `member_auth` protocol, `payment.create` and `payment.read`, and `payment.cancel` in payment scope, and `ramp.onramp.create` in ramp scope for funding. Check the read statements for member registrations, allowed origins, redirects, available chains, workspace tokens and funding status. Resolve required approvals before startup. Never grant wildcard or workforce access.
2. Under **Settings → Member Authentication**, create an OIDC registration for the member key. Use the directory-specific issuer and JWKS URI, application client ID as audience, `RS256`, and `authorization_nonce`. Register `https://localhost:7444` and both callbacks above with purpose `authorization_result`. Enable fresh action authorization. Record the exact provider namespace and final configuration version.
3. Check the sandbox fee schedule is committed. Pick a certified fungible direct-send deployment on an eligible test EVM chain. For funding use a sandbox ramp-enabled dUSDC deployment. Check member consent, verification and spending requirements. Use only test assets.

## Configure the Process

Use the following environment variables in a private development process. Keep the server and SQL credentials in an owner-only secret store. No configuration file is loaded by the app for these variables.

| Setting | Source | Handling |
| --- | --- | --- |
| `INVOICE_MODE` | `sandbox` for the live sandbox entry. Default is `preview`. | Local switch |
| `INVOICE_PORT` | Optional loopback port, default 7444. Update the registered origin and both callbacks together. | Public |
| `ENTRA_TENANT_ID`, `ENTRA_CLIENT_ID` | Directory and application GUIDs | Registration IDs |
| `ENTRA_CLIENT_SECRET` | Web application secret value | Secret |
| `XKOVA_WORKSPACE`, `XKOVA_APPLICATION` | Sandbox workspace and member application IDs | Registration IDs |
| `XKOVA_PROVIDER_NAMESPACE`, `XKOVA_CONFIG_VERSION` | Current member registration | Server settings |
| `XKOVA_PUBLISHABLE_KEY` | Sandbox member application selector | Public selector |
| `XKOVA_API_KEY` | Dedicated sandbox credential | Secret |
| `XKOVA_TOKEN_DEPLOYMENT` | Workspace token deployment ID | Server setting |
| `INVOICE_DATABASE` | SQL Server connection string with a dedicated database, encrypted transport and verified certificate | Secret |
| `INVOICE_VAULT_KEY` | 32 random bytes encoded as standard Base64. Keep stable across restarts. | Secret |

Use SQL Server Developer on a supported x64 host. A Windows ARM64 client can connect to that host. [SQL Server 2025 platform limits](https://learn.microsoft.com/en-us/sql/sql-server/sql-server-2025-known-issues). Pre-create a dedicated database and apply [the migration](../src/Migrations/001_records.sql) with schema creation rights. At startup the app checks the migration, obtains application locks and purges expired rows. Grant the runtime only the required table operations and lock access. Bind to localhost and use a trusted local development environment.

Run `dotnet run --project src --no-restore` after the README restore. Confirm the **Sandbox** badge. Sign in with two separate member profiles in separate browser contexts. Check the required policies, set up the two wallets and verify chain readiness. Share the payer’s member ID privately with the requester. Save and edit a draft, verify totals and issue it. Share its reference privately with the payer. Open it from **Find an Invoice**, check the requester and total and fund a small test balance from the payer’s own savings if needed. Refresh until the funds arrive. Approve, authorize and sign through the hosted page. Refresh both views for a confirmed receipt. Sign out of each profile.

## Code and Tests

[Invoice rules](../src/Domain/Invoice.cs) freeze each revision and validate integer totals. [InvoiceService](../src/Infrastructure/InvoiceService.cs) serializes edits, validates participants, saves request and funding keys, and verifies the spawned transaction. [PaymentSigning](../src/Infrastructure/PaymentSigning.cs) hands the exact payment to XKOVA. [Workspace](../src/Components/Workspace.razor) renders both roles.

Run the README test command with `INVOICE_TEST_SQLSERVER` set only in the test process to use an isolated SQL Server database named `invoice_tests`. The test creates tables and purges expired records. Never point it to the application database. Leave this setting unset for in-process tests.

## Recovery

- A rejected startup indicates missing trust, configuration, database, or grant checks. Verify exact IDs and versions. Never log tokens, callbacks, connection strings or whole SDK objects.
- If a response is lost, refresh first. Recover only the saved request in its original session with its original idempotency key. An unresolved submission stays blocked. Reconcile it through the authorized sandbox before another attempt. Recheck status after signing. A confirmed payment can still be affected by a chain reorganization.
- Session, proof and intent records follow their own expiry deadlines. The selected invoice is retained for 30 days. Drafts and closed invoices have a 90-day retention deadline from the last checkpoint. Unresolved creations must survive restarts. Resolve them before changing registration versions, vault keys or data stores. Restore matching database and key backups together. Never reset the database to retry a payment.
- These tests use a signed local provider fixture. A real Entra directory and XKOVA acceptance are separate checks. No provider credentials or signing approvals are needed to run the public unit suite.

See [signed webhook setup and retention](webhooks.md) for optional read-only event processing.
