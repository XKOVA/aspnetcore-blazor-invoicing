# Stablecoin Invoicing With ASP.NET Core and Blazor

Issue a fixed-total invoice, switch to the named payer, fund a test wallet and verify the resulting payment. Preview uses fictional participants and assets. Sandbox integration is under development with Microsoft Entra ID, SQL Server and the XKOVA .NET packages.

## Development Checks

Use .NET SDK 10.0.405. The projects pin `XKOVA.SDK` and `XKOVA.Browser` at exactly `0.1.0-alpha.1` and restore them from nuget.org. The independent test project builds the app. Browser checks require Node.js 22 and bundled Chromium.

Use Node.js 22.23.4 and npm to build the local preview guide before the .NET build.

```sh
npm ci --ignore-scripts
npm run build
dotnet restore tests --locked-mode --source https://api.nuget.org/v3/index.json
dotnet build tests --no-restore
dotnet run --project tests --no-build
npx playwright install chromium
npm test
dotnet run --project src --no-build
```

Open [the app](https://localhost:7444). The loopback certificate is temporary and self-signed. [Plan](docs/implementation-plan.md) and [check status](docs/tracking.md).

## Try the Preview

Choose **Sign In as Requester**. Edit the example line totals and save a draft. Issue it and switch to the payer. Fund the wallet and check funding before approving the request. Simulate fresh authorization, then simulate signing. Check status to see the receipt. You can switch back to the requester to print it. The preview uses a separate in-memory ledger per browser and loses it on restart.

For Microsoft Entra ID, SQL Server, permissions, SDK calls and recovery see [sandbox setup](docs/sandbox.md).

After restoring, run `node scripts/check.mjs` to review source hygiene and the dependency inventory. See [dependencies and reporting](docs/dependencies.md). The Windows CI definition targets the published packages and remains unverified until those versions are on NuGet.

## Guided Preview

Choose **Start Guided Tour** to begin at the current task. Use **Next** and **Back** to read the explanation. **Try This Step** moves focus to the real control. You enter the values, switch roles and perform each action. **Pause Tour** keeps the current task available. **Resume Tour** and **End Tour** leave your records intact. The guide runs only in synthetic preview and forgets its position on reload. Reopening it uses the saved application state.

The Blazor component publishes a chapter name. [Chapter text and targets](guide/chapters.js) stay separate from application commands. Run `npm run build` after editing the guide and before rebuilding the application. The second browser suite starts a fresh preview server on `E2E_TOUR_PORT`, which defaults to the ordinary test port plus 100. Keep both loopback ports free.

See [tested versions and limits](docs/compatibility.md) for the current Windows, SQL Server and identity results.

Optional [signed webhook deliveries](docs/webhooks.md) use a separate observer key and SQL Server inbox.
