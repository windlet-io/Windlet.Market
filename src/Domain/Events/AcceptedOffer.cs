namespace Domain.Events;

/// <summary>One offer an order accepts (behavioralstate/spec#252): the offer's id on the menu and its price per second when the order was queued, its disk included.</summary>
public record AcceptedOffer(string Offer, decimal PricePerSecond);
