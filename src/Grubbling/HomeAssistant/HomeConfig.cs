using System.Text.Json.Serialization;

namespace Grubbling.HomeAssistant;

// The part of GET api/config that Grubbling reads. The zone is an IANA id, such as Europe/Stockholm.
public sealed record HomeConfig([property: JsonPropertyName("time_zone")] string? TimeZone);
