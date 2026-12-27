using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0006, AC-1 and AC-2: BR-2's final states and BR-4 on the quote itself.</summary>
public class QuoteOutcomeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);

    public static TheoryData<QuoteStatus, string, QuoteStatus?> Transitions()
    {
        var allowed = new Dictionary<(QuoteStatus, string), QuoteStatus>
        {
            [(QuoteStatus.Gonderildi, "win")] = QuoteStatus.Kazanildi,
            [(QuoteStatus.Gonderildi, "lose")] = QuoteStatus.Kaybedildi,
            [(QuoteStatus.Revizyonda, "lose")] = QuoteStatus.Kaybedildi,
            [(QuoteStatus.Taslak, "abandon")] = QuoteStatus.Vazgecildi,
            [(QuoteStatus.Gonderildi, "abandon")] = QuoteStatus.Vazgecildi,
            [(QuoteStatus.Revizyonda, "abandon")] = QuoteStatus.Vazgecildi,
            [(QuoteStatus.Taslak, "edit")] = QuoteStatus.Taslak,
            [(QuoteStatus.Taslak, "send")] = QuoteStatus.Gonderildi,
            [(QuoteStatus.Revizyonda, "send")] = QuoteStatus.Gonderildi,
            [(QuoteStatus.Gonderildi, "revise")] = QuoteStatus.Revizyonda,
            [(QuoteStatus.Revizyonda, "revise")] = QuoteStatus.Revizyonda,
        };
        var data = new TheoryData<QuoteStatus, string, QuoteStatus?>();
        foreach (var from in Enum.GetValues<QuoteStatus>())
        {
            foreach (var operation in new[] { "win", "lose", "abandon", "edit", "send", "revise" })
            {
                data.Add(from, operation, allowed.TryGetValue((from, operation), out var to) ? to : null);
            }
        }

        return data;
    }

    /// <summary>All six states × every operation: the table of Req 1 and nothing else.</summary>
    [Theory]
    [MemberData(nameof(Transitions))]
    public void BR2_Transitions_AreExactlyTheSpecs(QuoteStatus from, string operation, QuoteStatus? to)
    {
        var quote = InStatus(from);
        var before = Snapshot(quote);

        var result = operation switch
        {
            "win" => quote.Win(Now),
            "lose" => quote.Lose("DIGER", "başka", Now.AddDays(1)),
            "abandon" => quote.Abandon("başka", Now.AddDays(1)),
            "edit" => quote.EditDraft(Guid.NewGuid(), Guid.NewGuid(), "yeni başlık"),
            "send" => quote.Send(Today, Today),
            _ => quote.Revise(),
        };

        if (to is { } expected)
        {
            result.IsSuccess.ShouldBeTrue();
            quote.Status.ShouldBe(expected);
            (quote.ClosedAt is not null).ShouldBe(QuoteStatuses.Closed.Contains(expected));
            (quote.LossReason is not null).ShouldBe(expected == QuoteStatus.Kaybedildi);
        }
        else
        {
            result.Error!.Kind.ShouldBe(ErrorKind.InvalidState);
            Snapshot(quote).ShouldBe(before);
        }
    }

    [Theory]
    [InlineData("FIYAT", LossReason.Fiyat)]
    [InlineData("RAKIP", LossReason.Rakip)]
    [InlineData("ZAMANLAMA", LossReason.Zamanlama)]
    [InlineData("DIGER", LossReason.Diger)]
    public void BR4_FourReasons_AreAccepted(string code, LossReason reason)
    {
        var quote = InStatus(QuoteStatus.Gonderildi);

        quote.Lose(code, "  " + new string('n', 500) + " ", Now).IsSuccess.ShouldBeTrue();

        (quote.LossReason, quote.ClosingNote, quote.ClosedAt).ShouldBe((reason, new string('n', 500), Now));
    }

    [Theory]
    [InlineData(null, FieldReason.Required)]
    [InlineData(" ", FieldReason.Required)]
    [InlineData("fiyat", FieldReason.Invalid)]
    [InlineData("0", FieldReason.Invalid)]
    public void BR4_NoOrUnknownReason_IsRefusedAndNothingChanges(string? code, string reason)
    {
        var quote = InStatus(QuoteStatus.Gonderildi);
        var before = Snapshot(quote);

        var result = quote.Lose(code, new string('n', 501), Now);

        result.Error!.Fields.ShouldBe(new Dictionary<string, string> { ["reason"] = reason, ["note"] = FieldReason.TooLong }, ignoreOrder: true);
        Snapshot(quote).ShouldBe(before);
    }

    /// <summary>The state is refused before the fields, as everywhere (plan 0006).</summary>
    [Fact]
    public void WrongState_IsSaidBeforeBadFields()
    {
        InStatus(QuoteStatus.Taslak).Lose(null, new string('n', 501), Now).Error!.Kind.ShouldBe(ErrorKind.InvalidState);
        InStatus(QuoteStatus.Kazanildi).Abandon(new string('n', 501), Now).Error!.Kind.ShouldBe(ErrorKind.InvalidState);
    }

    [Fact]
    public void Abandon_NeedsNoNote_ButLimitsIt()
    {
        var quote = InStatus(QuoteStatus.Taslak);

        quote.Abandon(new string('n', 501), Now).Error!.Fields["note"].ShouldBe(FieldReason.TooLong);
        quote.Status.ShouldBe(QuoteStatus.Taslak);
        quote.Abandon("   ", Now).IsSuccess.ShouldBeTrue();
        (quote.Status, quote.ClosingNote, quote.LossReason).ShouldBe((QuoteStatus.Vazgecildi, null, null));
    }

    [Fact]
    public void Codes_RoundTrip()
    {
        foreach (var status in Enum.GetValues<QuoteStatus>())
        {
            QuoteStatuses.TryParse(status.Code(), out var read).ShouldBeTrue();
            read.ShouldBe(status);
        }

        QuoteStatuses.Open.Concat(QuoteStatuses.Closed).ShouldBe(Enum.GetValues<QuoteStatus>());
    }

    private static object Snapshot(Quote quote) =>
        (quote.Status, quote.CurrentRevision, quote.Version, quote.Title, quote.ClosedAt, quote.LossReason, quote.ClosingNote);

    private static Quote InStatus(QuoteStatus status)
    {
        var quote = Quote.Open(Guid.NewGuid(), 2026, 1, Guid.NewGuid(), Guid.NewGuid(), "Pompa bakımı", Now);
        if (status == QuoteStatus.Vazgecildi)
        {
            quote.Abandon(null, Now);
        }
        else if (status != QuoteStatus.Taslak)
        {
            quote.Send(Today, Today);
        }

        _ = status switch
        {
            QuoteStatus.Revizyonda => quote.Revise(),
            QuoteStatus.Kazanildi => quote.Win(Now),
            QuoteStatus.Kaybedildi => quote.Lose("FIYAT", null, Now),
            _ => null,
        };
        quote.Status.ShouldBe(status);
        return quote;
    }
}
