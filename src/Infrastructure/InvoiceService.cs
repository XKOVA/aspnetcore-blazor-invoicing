using Invoicing.Domain;
using System.Text.Json;
using XKOVA.SDK;
using XKOVA.SDK.MemberBff;
using XKOVA.SDK.Models;
using XKOVA.Browser;
using Invoice = Invoicing.Domain.Invoice;

namespace Invoicing.Infrastructure;

internal sealed record Selection(string Version, string? Reference, int Revision, string Session, WalletSnapshot Wallet);
internal sealed record Funding(string Reference, string Session, string Amount, string Savings, string Pool, string Target,
    DateTimeOffset Started, string? Id = null, string Status = "Unknown", string? Hash = null);
internal sealed record Record(Invoice Invoice, SandboxAsset Asset, string Receiver, string Destination, string Key,
    string? Sender = null, string? Source = null, string? Attempt = null, string? ApprovalSession = null, DateTimeOffset? Until = null, Funding? Funds = null);

/// <summary>The document lock covers all participants. A member's selected reference grants no invoice access.</summary>
public sealed class InvoiceService(SandboxSettings settings, MemberLogin login, XKOVAMemberBffClient bff, PaymentSigning signing)
{
    private readonly RecordStore<Selection> focus = new(settings.Vault, "selection", _ => DateTimeOffset.UtcNow.AddDays(30));
    private readonly RecordStore<Record> records = new(settings.Vault, "invoice", r =>
        r.Invoice.Stage is "Paid" or "Draft" or "Cancelled" or "Declined" ? DateTimeOffset.UtcNow.AddDays(90) : DateTimeOffset.MaxValue);
    private readonly Intents intents = new(settings.Vault);
    private static WalletError Unavailable() => new("This invoice is unavailable to the signed-in member.", 403);
    private static string New() => MemberActionReference.Create();

    public Task<(View View, string? Next)> Run(ResolvedMemberResources<MemberBinding> resolved, string session,
        Command? input, HttpResponse response, CancellationToken token)
    {
        var member = resolved.Resources;
        var actor = member.AccountHolderId;
        return focus.RunExclusiveAsync<(View, string?)>(actor, async ct =>
        {
            var selection = await focus.GetAsync(actor, ct);
            if (input != null && (selection?.Version != input.Version || selection.Session != session))
                throw new WalletError("Refresh to use the latest invoice revision.");
            var asset = await SandboxAsset.Select(settings, settings.Deployment, ct);
            var wallet = await WalletSnapshot.Read(member, asset, ct);
            var command = input?.Action;
            var reference = selection?.Reference;
            var version = New();
            string? next = null;
            async Task<(View, string?)> Project(Record? record)
            {
                var doc = record?.Invoice;
                var customer = doc?.Payer == actor;
                var selectionNow = new Selection(version, doc?.Reference, doc?.Revision ?? 0, session, wallet);
                if (selection == null) await focus.PutAsync(actor, selectionNow, ct);
                else await focus.ReplaceAsync(actor, selectionNow, ct);
                return (new View(version, actor, customer ? "Payer" : "Requester", doc, asset.Symbol, wallet.Ready,
                    wallet.Balances.SingleOrDefault()?.Value, customer ? record?.Funds?.Status : null,
                    customer ? record?.Funds?.Hash : null, wallet.Address, wallet.Missing.Select(p => p.Url).ToArray()), next);
            }
            if (command == "open")
            {
                if (input!.Reference is not { Length: 43 }) throw Unavailable();
                reference = input.Reference;
            }
            if (command == "new") return await Project(null);
            if (command == "consent" && wallet.Missing.Length > 0 && selection!.Wallet.Missing.SequenceEqual(wallet.Missing))
            {
                await member.Self.AcceptConsentsAsync(new()
                {
                    Accepted = wallet.Missing.Select(p => new ConsentAccept
                    {
                        PolicyType = p.Type,
                        Version = p.Version,
                        Source = "invoice_starter"
                    }).ToList()
                }, new() { IdempotencyKey = "consent-" + input!.Version }, ct);
            }
            if (command == "provision" && !wallet.Ready && wallet.Missing.Length == 0)
                await member.Self.EnsureWalletProvisioningAsync(new() { IdempotencyKey = "wallet-" + input!.Version }, ct);
            if (command is "save" or "issue" or "fund" or "approve" or "authorize")
            {
                if (!wallet.Ready || selection!.Wallet.WalletId != wallet.WalletId || selection.Wallet.Asset != asset)
                    throw new WalletError("Refresh and verify the ready wallet and asset.");
            }
            if (reference == null)
            {
                if (command == "save")
                {
                    var doc = Invoice.Save(null, actor, input!.Payer ?? "", input.Lines, asset.Decimals);
                    var record = new Record(doc, asset, wallet.WalletId!, wallet.Address!, New());
                    await records.PutAsync(doc.Reference, record, ct);
                    return await Project(record);
                }
                if (command is not (null or "refresh" or "consent" or "provision")) throw Unavailable();
                return await Project(null);
            }
            return await records.RunExclusiveAsync<(View, string?)>(reference, async inner =>
            {
                var record = await records.GetAsync(reference, inner);
                if (record == null || record.Asset != asset || !record.Invoice.CanRead(actor)) throw Unavailable();
                var doc = record.Invoice;
                if (command is not (null or "open" or "refresh" or "consent" or "provision") &&
                    (input!.Reference != reference || selection!.Revision != doc.Revision)) throw new WalletError("Invoice changed. Refresh and review.");
                async Task Save(Record updated)
                {
                    await records.ReplaceAsync(reference, updated, CancellationToken.None);
                    record = updated; doc = updated.Invoice;
                }
                if (doc.RequestId != null && command != "save") await Save(await Reconcile(member, record, inner));
                if (command == "save")
                {
                    var edited = Invoice.Save(doc, actor, input!.Payer ?? "", input.Lines, asset.Decimals);
                    await Save(new(edited, asset, wallet.WalletId!, wallet.Address!, New()));
                }
                else if (command == "issue")
                {
                    doc.Require(actor, true, "Draft", "Issuing");
                    if (wallet.WalletId != record.Receiver || wallet.Address != record.Destination) throw Unavailable();
                    if (doc.Stage == "Draft") await Save(record with { Invoice = doc with { Stage = "Issuing" }, Until = DateTimeOffset.UtcNow.AddHours(1) });
                    if (record.Until <= DateTimeOffset.UtcNow) throw new WalletError("Reconcile this request before issuing another.");
                    var request = await member.PaymentRequests.CreatePaymentRequestAsync(new()
                    {
                        Payer = new() { AccountHolderId = doc.Payer },
                        Amount = doc.Total,
                        TokenDeploymentId = asset.Id,
                        Memo = doc.Memo,
                        RequireMemberPayer = true,
                        NotifyRecipient = false
                    }, options: new() { IdempotencyKey = record.Key }, cancellationToken: inner);
                    await Save(CheckRequest(record, request));
                }
                else if (command is "decline" or "cancel")
                {
                    doc.Require(actor, command == "cancel", "Issued");
                    var options = new XKOVAMutationOptions { IdempotencyKey = command + "-" + record.Key };
                    var result = command == "cancel" ?
                        await member.PaymentRequests.CancelPaymentRequestByPostAsync(doc.RequestId!, options: options, cancellationToken: inner) :
                        await member.PaymentRequests.DeclinePaymentRequestAsync(doc.RequestId!, options: options, cancellationToken: inner);
                    await Save(CheckRequest(record, result));
                }
                else if (command == "fund")
                {
                    doc.Require(actor, false, "Issued");
                    if (!asset.Funding) throw new WalletError("Select a sandbox ramp-enabled asset.");
                    if (record.Funds == null)
                    {
                        var cents = Amounts.Units(input!.Amount, 2);
                        if (cents > 10000) throw new WalletError("Enter up to 100 sandbox USD.");
                        var bank = await member.Self.SandboxBankingContextAsync(inner);
                        if (bank?.AccountHolderId != actor) throw Unavailable();
                        await Save(record with
                        {
                            Funds = new(New(), session, Amounts.Text(cents, 2), bank.SavingsBankAccountId,
                            bank.PoolBankAccountId, wallet.Address!, DateTimeOffset.UtcNow)
                        });
                    }
                    var funds = record.Funds!;
                    if (funds.Session != session || funds.Target != wallet.Address || funds.Id != null || funds.Started.AddHours(1) <= DateTimeOffset.UtcNow)
                        throw new WalletError("Reconcile the existing funding request.");
                    var result = await member.Ramps.CreateFundingRequestAsync(new()
                    {
                        AccountHolderId = actor,
                        Fiat = "USD",
                        FiatAmount = funds.Amount,
                        Stablecoin = "dUSDC",
                        SourceBankAccountId = funds.Savings,
                        PoolBankAccountId = funds.Pool,
                        DestinationAddress = funds.Target,
                        Chain = new ChainRef(JsonSerializer.SerializeToElement(new { kind = "evm", chain_id = long.Parse(asset.Chain) }))
                    },
                        options: new() { IdempotencyKey = funds.Reference }, cancellationToken: inner);
                    await Save(CheckFunding(record, result));
                }
                else if (command == "approve" && doc.PaymentId == null)
                {
                    doc.Require(actor, false, "Issued");
                    if (record.Funds is { Status: not "settled" } || wallet.Balances.Length != 1 ||
                        Amounts.Units(wallet.Balances[0].Value, asset.Decimals, true) < Amounts.Units(doc.Total, asset.Decimals))
                        throw new WalletError("Wait for sufficient settled funds before approving.");
                    if (record.Attempt == null)
                        await Save(record with { Attempt = New(), ApprovalSession = session, Sender = wallet.WalletId, Source = wallet.Address });
                    if (session != record.ApprovalSession || wallet.WalletId != record.Sender || wallet.Address != record.Source) throw Unavailable();
                    using var manager = await bff.ResolveActionIntentsAsync(session, login.Sessions, intents, inner) ?? throw Unavailable();
                    await manager.CreateAsync(new()
                    {
                        Reference = record.Attempt!,
                        BrowserOrigin = settings.Origin,
                        ReviewUri = settings.Origin + "/",
                        Request = new MemberPaymentRequestApprovalIntentRequest(doc.RequestId!, wallet.WalletId!, actor),
                        Review = new Dictionary<string, string> { { "invoice", reference }, { "amount", doc.Total }, { "recipient", record.Destination }, { "asset", asset.Id } }
                    }, inner);
                    var prepared = await manager.PrepareAsync(record.Attempt!, inner);
                    if (prepared.Prepared is not { ResourceType: "payment", Action: "sign" } resource) throw Unavailable();
                    await Save(record with { Invoice = doc with { PaymentId = resource.ResourceId, Stage = "Unknown" } });
                    await Save(await Reconcile(member, record, inner));
                }
                else if (command == "authorize")
                {
                    doc.Require(actor, false, "Awaiting Signature");
                    if (record.Sender != wallet.WalletId || record.Source != wallet.Address || record.ApprovalSession != session) throw Unavailable();
                    next = await signing.Begin(resolved, session, doc.PaymentId!, response, inner);
                }
                return await Project(record);
            }, ct);
        }, token);
    }

    private Record CheckFunding(Record record, FundingRequest? result)
    {
        var funds = record.Funds!;
        if (result == null || result.WorkspaceId != settings.Workspace || result.AccountHolderId != record.Invoice.Payer ||
            result.IdempotencyKey != funds.Reference || result.Chain.Ref != record.Asset.Chain || !result.Chain.IsTestnet ||
            funds.Id != null && funds.Id != result.Id) throw Unavailable();
        return record with { Funds = funds with { Id = result.Id, Status = result.State, Hash = result.State == "settled" ? result.TransactionHash : null } };
    }

    internal static Record CheckRequest(Record record, PaymentRequest? request)
    {
        var doc = record.Invoice;
        if (request == null || request.RequesterId.Value != doc.Requester || request.PayerId.Value != doc.Payer ||
            request.Memo.Value != doc.Memo || request.TokenDeploymentId.Value != record.Asset.Id ||
            Amounts.Units(request.Amount.Value, record.Asset.Decimals) != Amounts.Units(doc.Total, record.Asset.Decimals) ||
            string.IsNullOrWhiteSpace(request.Id.Value) || doc.RequestId != null && doc.RequestId != request.Id.Value) throw Unavailable();
        var spawned = request.SpawnedTxnId.IsSet ? request.SpawnedTxnId.Value : null;
        if (doc.PaymentId != null && doc.PaymentId != spawned) throw Unavailable();
        var stage = request.State.Value switch
        {
            "pending" => "Issued",
            "approved" => "Processing",
            "declined" => "Declined",
            "cancelled" => "Cancelled",
            "expired" => "Expired",
            _ => "Unknown"
        };
        return record with { Invoice = doc with { RequestId = request.Id.Value, PaymentId = spawned, Stage = stage } };
    }

    private async Task<Record> Reconcile(XKOVAMemberResources member, Record record, CancellationToken ct)
    {
        if (record.Funds?.Id != null && record.Invoice.Payer == member.AccountHolderId)
            record = CheckFunding(record, await member.Ramps.GetFundingRequestAsync(record.Funds.Id, ct));
        record = CheckRequest(record, await member.PaymentRequests.GetPaymentRequestAsync(record.Invoice.RequestId!, ct));
        var invoice = record.Invoice;
        if (invoice.PaymentId == null) return record;
        var payment = await member.Payments.GetPaymentAsync(invoice.PaymentId, cancellationToken: ct);
        if (payment == null || payment.Id != invoice.PaymentId || payment.FromAccountHolderId != invoice.Payer ||
            payment.ToAccountHolderId != invoice.Requester || payment.TokenDeploymentId != record.Asset.Id ||
            payment.Chain.Ref != record.Asset.Chain || !payment.Chain.IsTestnet || payment.FromWalletId != record.Sender ||
            !payment.FromWalletAddress.Equals(record.Source, StringComparison.OrdinalIgnoreCase) ||
            !payment.ToAddress.Equals(record.Destination, StringComparison.OrdinalIgnoreCase) ||
            payment.ToWalletId != null && payment.ToWalletId != record.Receiver ||
            Amounts.Units(payment.GrossAmount, record.Asset.Decimals) != Amounts.Units(invoice.Total, record.Asset.Decimals)) throw Unavailable();
        return record with { Invoice = invoice.WithPayment(payment.Id, payment.Status, payment.TxRef) };
    }
}
