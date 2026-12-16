# Invoicing Contributor Guide

Read [README](README.md), [plan](docs/implementation-plan.md) and [status](docs/tracking.md). Keep this repository independently extractable. Run the README checks after changes. Use only the public .NET SDK. Keep source, examples and CI free of secrets, identity records and live evidence.

Keep revision checks and integer math in src/Domain, SQL Server and SDK calls in src/Infrastructure and member controls in src/Components. Require an authenticated requester for draft changes and issue. Only the named payer can approve, decline or authorize a payment. Authenticate each actor with single-tenant Microsoft Entra ID. Never infer identity from email. Preserve server-bound sessions, verified action proofs and the distinction between request approval, signing and settlement. Keep an uncertain mutation tied to one durable attempt.

Run `npm ci --ignore-scripts` and `npm run build` before the .NET build. Keep the TourKit guide preview-only. Only a chapter identifier goes from the Blazor view into the guide. Use in-memory storage and explicit user action at every handoff. Never include form values, recorder, analytics or automatic submissions. Run `npm test` for both isolated preview suites. Review the generated licenses when dependencies change.
