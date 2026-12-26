using Scorecard.Domain.Customers;

namespace Scorecard.Application.Customers.Contracts;

/// <summary>What another module may know of a customer's title before it asks for the customer.</summary>
public static class CustomerTitles
{
    public const int MaxLength = Customer.TitleMaxLength;
}
