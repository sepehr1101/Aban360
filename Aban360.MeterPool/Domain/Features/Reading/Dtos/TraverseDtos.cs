using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace Aban360.MeterPool.Domain.Features.Reading.Dtos;

public sealed record TraverseSummaryDto(int Id, string Title);
public sealed record TraverseZoneDto(int ZoneId, string ZoneTitle);
public sealed record TraverseDetailDto(int Id, string Title, string Definition, IReadOnlyList<TraverseZoneDto> Zones);

public sealed class TraverseSaveDto : IValidatableObject
{
    [Required, StringLength(200)]
    public string Title { get; init; } = string.Empty;

    [Required]
    public string Definition { get; init; } = string.Empty;

    [Required]
    public required int[] ZoneIds { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!IsJsonDefinition(Definition))
        {
            yield return new ValidationResult("تعریف پیمایش باید یک شیء یا آرایهٔ JSON معتبر باشد.", [nameof(Definition)]);
        }
    }

    private static bool IsJsonDefinition(string definition)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(definition);
            return document.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
