# Invoicing Status

Maintainers own [INV-01 through INV-04](implementation-plan.md). Local validation is in progress.

The preview covers draft editing, issue, requester and payer isolation, forced funding, payer approval and payment confirmation. Local checks include keyboard navigation and rejection of invalid browser requests.

Live acceptance is pending for requester and payer binding, invoice issue, forced funding, signing and receipt reconciliation for both parties.

See [compatibility evidence](compatibility.md) for the tested revision and outstanding checks.

The preview guide is available from the header. The local Chromium suite passed three guide cases on a separate preview server, including both viewport sizes, keyboard navigation, current-work recovery, missing controls and focus inside the receipt. Navigation leaves application actions to the user. See [the tour tests](../tests/browser/guide.spec.mjs). This evidence covers synthetic preview only.

The [optional webhook handler](webhooks.md) verifies signed raw bytes and records encrypted deliveries. Synthetic checks cover malformed deliveries and delayed acknowledgement. Qualify resource reads with a real sandbox observer key before enabling this feature for a live test.
