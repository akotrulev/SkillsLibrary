using System.Text.Json;
using System.Text.Json.Serialization;
using Samples.Queries;

namespace Samples.Performance;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(PaymentItem))]
[JsonSerializable(typeof(IReadOnlyList<PaymentItem>))]
public sealed partial class FeedJson : JsonSerializerContext;
