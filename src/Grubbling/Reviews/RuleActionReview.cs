namespace Grubbling.Reviews;

// One service call of a rule run. Followed is null when the device was not judged, such as for a notification.
public sealed record RuleActionReview(string Service, string? EntityId, bool? Followed);
