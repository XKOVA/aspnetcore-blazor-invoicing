using System.Numerics;
using System.Text.RegularExpressions;
using XKOVA.Browser;

namespace Invoicing.Domain;

public sealed record Line(string Description, string Total);
public sealed record Command(string Action, string Version, string? Reference = null, string? Payer = null, Line[]? Lines = null, string? Amount = null);
public sealed record Invoice(string Reference, int Revision, string Requester, string Payer, Line[] Lines, string Total, string Stage,
    string? RequestId = null, string? PaymentId = null, string? Transaction = null)
{
    public string Memo => $"Invoice {Reference} revision {Revision}";
    public bool CanRead(string member) => member == Requester || member == Payer && Stage is not ("Draft" or "Issuing");
    public void Require(string member, bool requester, params string[] stages)
    {
        if (member != (requester ? Requester : Payer)) throw new WalletError("This member cannot perform that action.", 403);
        if (!stages.Contains(Stage)) throw new WalletError("Refresh the invoice before continuing.");
    }
    public static Invoice Save(Invoice? previous, string member, string payer, Line[]? lines, int precision)
    {
        previous?.Require(member, true, "Draft");
        if (member == payer || string.IsNullOrWhiteSpace(payer) || payer.Length > 100 || payer.Any(char.IsWhiteSpace))
            throw new WalletError("Choose a different enrolled payer.");
        if (lines is not { Length: > 0 and <= 12 }) throw new WalletError("Enter one to twelve items.");
        var total = BigInteger.Zero;
        var clean = lines.Select(line =>
        {
            if (line == null || string.IsNullOrWhiteSpace(line.Description) || line.Description.Length > 100 || line.Description.Any(char.IsControl))
                throw new WalletError("Add a short description to every item.");
            var units = Amounts.Units(line.Total, precision);
            total += units;
            return new Line(line.Description.Trim(), Amounts.Text(units, precision));
        }).ToArray();
        if (total >= BigInteger.One << 256) throw new WalletError("Invoice exceeds the amount limit.");
        return new(previous?.Reference ?? MemberActionReference.Create(), (previous?.Revision ?? 0) + 1, member, payer, clean, Amounts.Text(total, precision), "Draft");
    }
    public Invoice WithPayment(string paymentId, string status, string? hash)
    {
        if (string.IsNullOrEmpty(paymentId) || PaymentId != null && paymentId != PaymentId)
            throw new WalletError("The payment reference changed.");
        var stage = status switch
        {
            "confirmed" => "Paid",
            "pending_sign" => "Awaiting Signature",
            "failed" or "blocked" or "cancelled" or "reorg_detected" => "Stopped",
            "on_chain_pending" or "submission_pending" => "Processing",
            "pending_compliance" or "pending_approval" => "In Review",
            _ => "Unknown"
        };
        return this with { PaymentId = paymentId, Stage = stage, Transaction = stage == "Paid" ? hash : null };
    }
}
public sealed record View(string Version, string? Member, string Role, Invoice? Document, string Symbol, bool Ready,
    string? Balance, string? Funding = null, string? FundingHash = null, string? Address = null, string[]? Policies = null);

/// <summary>Separate synthetic actor state for each preview. No API credentials or live clients.</summary>
public sealed class PreviewSession(TimeProvider clock)
{
    private readonly object gate = new();
    private Invoice? document;
    private string? member, funding;
    private BigInteger balance;
    private string version = MemberActionReference.Create();
    private DateTimeOffset? deadline;
    public View Read()
    {
        lock (gate) return new(version, member, member ?? "Signed Out", member != null && document?.CanRead(member) == true ? document : null,
            "dUSDC", true, member == "Payer" ? Amounts.Text(balance, 6) : null, member == "Payer" ? funding : null);
    }
    public View Apply(Command command)
    {
        lock (gate)
        {
            if (command.Version != version) throw new WalletError("A newer version is available. Refresh to continue.");
            var actor = member;
            if (command.Action == "login" && actor == null) member = "Requester";
            else if (actor == null) throw new WalletError("Sign in first.", 401);
            else if (command.Action == "logout") { member = null; deadline = null; }
            else if (command.Action == "switch") { member = actor == "Requester" ? "Payer" : "Requester"; deadline = null; }
            else if (command.Action == "save")
            {
                if (actor != "Requester") throw new WalletError("Only the requester can save a draft.", 403);
                document = Invoice.Save(document, actor, "Payer", command.Lines, 6);
            }
            else
            {
                var invoice = document ?? throw new WalletError("Create a draft first.");
                if (command.Reference != invoice.Reference) throw new WalletError("Refresh this invoice.");
                switch (command.Action)
                {
                    case "issue":
                        invoice.Require(actor, true, "Draft");
                        document = invoice with { Stage = "Issued", RequestId = MemberActionReference.Create() }; break;
                    case "cancel":
                        invoice.Require(actor, true, "Issued");
                        document = invoice with { Stage = "Cancelled" }; break;
                    case "decline":
                        invoice.Require(actor, false, "Issued");
                        document = invoice with { Stage = "Declined" }; break;
                    case "fund":
                        invoice.Require(actor, false, "Issued");
                        if (funding != null) throw new WalletError("Check the original funding request.");
                        funding = "Pending"; break;
                    case "refresh" when funding == "Pending" && actor == "Payer":
                        balance += Amounts.Units(invoice.Total, 6); funding = "Settled"; break;
                    case "approve":
                        invoice.Require(actor, false, "Issued");
                        if (balance < Amounts.Units(invoice.Total, 6)) throw new WalletError("Fund the payer wallet first.");
                        document = invoice.WithPayment(MemberActionReference.Create(), "pending_sign", null); break;
                    case "authorize":
                        invoice.Require(actor, false, "Awaiting Signature");
                        deadline = clock.GetUtcNow().AddMinutes(2);
                        document = invoice with { Stage = "Authorized" }; break;
                    case "sign":
                        invoice.Require(actor, false, "Authorized");
                        if (deadline == null || deadline <= clock.GetUtcNow()) throw new WalletError("Authorize this payment again.");
                        document = invoice.WithPayment(invoice.PaymentId!, "submission_pending", null); deadline = null; break;
                    case "refresh" when invoice.Stage == "Processing":
                        balance -= Amounts.Units(invoice.Total, 6);
                        document = invoice.WithPayment(invoice.PaymentId!, "confirmed", "synthetic-transfer"); break;
                    case "refresh": break;
                    case "new" when actor == "Requester" && invoice.Stage is "Paid" or "Cancelled" or "Declined":
                        document = null; funding = null; break;
                    default: throw new WalletError("That action is unavailable.");
                }
            }
            if (deadline == null && document?.Stage == "Authorized") document = document with { Stage = "Awaiting Signature" };
            version = MemberActionReference.Create();
            return Read();
        }
    }
}
