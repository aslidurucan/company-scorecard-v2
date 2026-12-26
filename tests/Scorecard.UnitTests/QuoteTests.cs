using Scorecard.Domain.Common;
using Scorecard.Domain.Quotes;
using Shouldly;

namespace Scorecard.UnitTests;

/// <summary>Spec 0004, AC-2, AC-7, AC-8 and AC-9: BR-1, BR-2 and BR-3 on the quote itself.</summary>
public class QuoteTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly QuoteTerms Terms = new(Money.Lira(395_000m), Today.AddDays(30), "kapsam");

    [Theory]
    [InlineData(1, "TKF-2026-001")]
    [InlineData(999, "TKF-2026-999")]
    [InlineData(1000, "TKF-2026-1000")]
    public void BR1_Number_HasThreeDigitsThenFour(int sequence, string expected) =>
        Quote.NumberOf(2026, sequence).ShouldBe(expected);

    [Fact]
    public void Open_StartsAsDraftR0()
    {
        var quote = InStatus(QuoteStatus.Taslak);

        quote.Status.ShouldBe(QuoteStatus.Taslak);
        quote.CurrentRevision.ShouldBe(0);
        quote.Version.ShouldBe(1);
        quote.Id.Version.ShouldBe(7);
        QuoteRevision.For(quote, Terms, Now).Number.ShouldBe(0);
    }

    /// <summary>Every state × every operation: the three transitions of Req 5 and nothing else.</summary>
    [Theory]
    [InlineData(QuoteStatus.Taslak, "edit", QuoteStatus.Taslak)]
    [InlineData(QuoteStatus.Taslak, "send", QuoteStatus.Gonderildi)]
    [InlineData(QuoteStatus.Taslak, "revise", null)]
    [InlineData(QuoteStatus.Gonderildi, "edit", null)]
    [InlineData(QuoteStatus.Gonderildi, "send", null)]
    [InlineData(QuoteStatus.Gonderildi, "revise", QuoteStatus.Revizyonda)]
    [InlineData(QuoteStatus.Revizyonda, "edit", null)]
    [InlineData(QuoteStatus.Revizyonda, "send", QuoteStatus.Gonderildi)]
    [InlineData(QuoteStatus.Revizyonda, "revise", QuoteStatus.Revizyonda)]
    public void BR2_Transitions_AreExactlyTheSpecs(QuoteStatus from, string operation, QuoteStatus? to)
    {
        var quote = InStatus(from);
        var before = (quote.Status, quote.CurrentRevision, quote.Version, quote.Title);

        var result = operation switch
        {
            "edit" => quote.EditDraft(Guid.NewGuid(), Guid.NewGuid(), "yeni başlık"),
            "send" => quote.Send(Today, Today),
            _ => quote.Revise(),
        };

        if (to is { } expected)
        {
            result.IsSuccess.ShouldBeTrue();
            quote.Status.ShouldBe(expected);
            quote.Version.ShouldBe(before.Version + 1);
        }
        else
        {
            result.Error!.Kind.ShouldBe(ErrorKind.InvalidState);
            (quote.Status, quote.CurrentRevision, quote.Version, quote.Title).ShouldBe(before);
        }
    }

    [Fact]
    public void Send_ValidUntilYesterday_IsRefusedAndNothingChanges()
    {
        var quote = InStatus(QuoteStatus.Taslak);

        var result = quote.Send(Today.AddDays(-1), Today);

        result.Error!.Fields["validUntil"].ShouldBe(FieldReason.Past);
        (quote.Status, quote.Version).ShouldBe((QuoteStatus.Taslak, 1));
    }

    [Fact]
    public void BR3_EditingADraft_KeepsR0()
    {
        var quote = InStatus(QuoteStatus.Taslak);
        var r0 = QuoteRevision.For(quote, Terms, Now);
        var (customer, owner) = (Guid.NewGuid(), Guid.NewGuid());

        quote.EditDraft(customer, owner, "yeni başlık").IsSuccess.ShouldBeTrue();
        r0.ReplaceDraft(quote, Terms with { Amount = Money.Lira(1m) });

        (quote.CustomerId, quote.OwnerId, quote.Title, quote.CurrentRevision).ShouldBe((customer, owner, "yeni başlık", 0));
        (r0.Number, r0.AmountValue).ShouldBe((0, 1m));
    }

    [Fact]
    public void BR3_Revisions_CountUpAndAreFrozen()
    {
        var quote = InStatus(QuoteStatus.Taslak);
        var r0 = QuoteRevision.For(quote, Terms, Now);
        quote.Send(Today, Today);

        Should.Throw<InvalidOperationException>(() => r0.ReplaceDraft(quote, Terms with { Note = "başka" }));
        quote.Revise();
        QuoteRevision.For(quote, Terms, Now).Number.ShouldBe(1);
        quote.Revise();
        QuoteRevision.For(quote, Terms, Now).Number.ShouldBe(2);
        r0.Note.ShouldBe("kapsam");
    }

    [Fact]
    public void Terms_AtTheLimits_AreAccepted()
    {
        var errors = new FieldErrors();

        var terms = QuoteTerms.Read("0.01", "2026-12-20", new string('n', 2000), noteRequired: false, Today, errors);

        errors.Any.ShouldBeFalse();
        terms!.Note!.Length.ShouldBe(2000);
    }

    [Fact]
    public void Terms_BeyondTheLimits_NameEveryField()
    {
        var errors = new FieldErrors();

        QuoteTerms.Read("0", "2026-12-19", new string('n', 2001), noteRequired: false, Today, errors).ShouldBeNull();

        errors.ToError().Fields.ShouldBe(new Dictionary<string, string>
        {
            ["amount"] = FieldReason.OutOfRange,
            ["validUntil"] = FieldReason.Past,
            ["note"] = FieldReason.TooLong,
        }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Terms_BlankNote_IsRefusedOnlyForARevision(bool noteRequired, bool accepted)
    {
        var errors = new FieldErrors();

        var terms = QuoteTerms.Read("1", "2026-12-20", "   ", noteRequired, Today, errors);

        (terms is not null).ShouldBe(accepted);
        errors.Any.ShouldBe(!accepted);
    }

    [Theory]
    [InlineData(null, FieldReason.Required)]
    [InlineData("20.12.2026", FieldReason.Invalid)]
    [InlineData("2026-02-30", FieldReason.Invalid)]
    public void Terms_UnreadableDate_IsRefused(string? date, string reason)
    {
        var errors = new FieldErrors();

        QuoteTerms.Read("1", date, null, noteRequired: false, Today, errors).ShouldBeNull();

        errors.ToError().Fields["validUntil"].ShouldBe(reason);
    }

    [Theory]
    [InlineData(200, null)]
    [InlineData(201, FieldReason.TooLong)]
    [InlineData(0, FieldReason.Required)]
    public void Text_LengthLimit_CountsAfterTrimming(int length, string? reason)
    {
        var errors = new FieldErrors();

        errors.Text("title", "  " + new string('b', length) + "  ", Quote.TitleMaxLength, required: true);

        (errors.Any ? errors.ToError().Fields["title"] : null).ShouldBe(reason);
    }

    [Fact]
    public void Text_NulCharacter_IsRefused()
    {
        var errors = new FieldErrors();

        errors.Text("title", "a\0b", 200, required: true).ShouldBeNull();

        errors.ToError().Fields["title"].ShouldBe(FieldReason.Invalid);
    }

    private static Quote InStatus(QuoteStatus status)
    {
        var quote = Quote.Open(Guid.NewGuid(), 2026, 1, Guid.NewGuid(), Guid.NewGuid(), "Pompa bakımı", Now);
        if (status != QuoteStatus.Taslak)
        {
            quote.Send(Today, Today);
        }

        if (status == QuoteStatus.Revizyonda)
        {
            quote.Revise();
        }

        return quote;
    }
}
