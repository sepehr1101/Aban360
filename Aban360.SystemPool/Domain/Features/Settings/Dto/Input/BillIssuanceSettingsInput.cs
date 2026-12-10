using System.ComponentModel.DataAnnotations;

namespace Aban360.SystemPool.Domain.Features.Settings.Dto.Input;

public sealed record BillIssuanceSettingsInput([Required] bool? EnableSingle, [Required] bool? EnableBatch);
