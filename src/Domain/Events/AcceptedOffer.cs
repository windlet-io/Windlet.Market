namespace Domain.Events;

/// <summary>
/// One offer an order accepts (behavioralstate/spec#252): the offer's id on the menu, its price per second when the order was queued, its
/// disk included, its model's display name and the device names its cards are matched by then (spec#253), so the order is placed only on a
/// card of a model it accepts, by the names it was taken with, whatever the menu says later.
/// </summary>
public record AcceptedOffer(string Offer, decimal PricePerSecond, string Model, IList<string> DeviceNames);
