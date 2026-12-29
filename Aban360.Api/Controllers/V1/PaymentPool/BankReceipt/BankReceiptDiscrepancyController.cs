using Microsoft.AspNetCore.Mvc;
using Aban360.PaymentPool.Application.Features.BankReceipt.Contracts;
using Aban360.PaymentPool.Domain.Features.BankReceipt.Dto;
using Aban360.PaymentPool.Application.Features.BankReceipt.Services;
using Aban360.Api.Controllers.V1.PaymentPool.BankReceipt;
using Aban360.Common.Exceptions;

namespace Aban360.Api.Controllers.V1.PaymentPool.BankReceipt
{
    [Route("v1/bank-receipt/discrepancy")]
    public sealed class BankReceiptDiscrepancyController : BaseController
    {
        private readonly IBankReceiptService _bankReceiptService;
        public BankReceiptDiscrepancyController(IBankReceiptService bankReceiptService)
        {
            _bankReceiptService = bankReceiptService;
        }

        [HttpPost("report")]
        public async Task<IActionResult> Report([FromBody] BankReceiptDiscrepancyReportInputDto input, CancellationToken cancellationToken) => Ok(await _bankReceiptService.BankReceiptDiscrepancyReportAsync(input, CurrentUser.UserId, cancellationToken));
        [HttpPost("{importId:guid}/{lineNumber:int}/description")]
        public async Task<IActionResult> Describe(Guid importId, int lineNumber, [FromBody] BankReceiptDiscrepancyDescriptionDto input, CancellationToken cancellationToken)
        {
            await _bankReceiptService.BankReceiptDiscrepancyDescribeAsync(importId, lineNumber, input, CurrentUser.UserId, cancellationToken);
            return Ok(new { ImportId = importId, LineNumber = lineNumber });
        }

        [HttpPost("{importId:guid}/{lineNumber:int}/resolve")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
        public async Task<IActionResult> Resolve(Guid importId, int lineNumber, [FromForm] string description, IFormFile? image, CancellationToken cancellationToken)
        {
            IFormCollection form = await Request.ReadFormAsync(cancellationToken);
            if (form.Files.Count > (image == null ? 0 : 1))
                throw new BaseException("حداکثر یک تصویر مستند با نام فیلد image قابل ارسال است.");
            using Stream? stream = image?.OpenReadStream();
            await _bankReceiptService.BankReceiptDiscrepancyResolveAsync(importId, lineNumber, description, stream, CurrentUser.UserId, cancellationToken);
            return Ok(new { ImportId = importId, LineNumber = lineNumber, IsResolved = true, HasAttachment = image != null, CanDescribe = false });
        }

        [HttpGet("{importId:guid}/{lineNumber:int}/attachment")]
        public async Task<IActionResult> Attachment(Guid importId, int lineNumber, CancellationToken cancellationToken)
        {
            BankReceiptDiscrepancyAttachment? attachment = await _bankReceiptService.BankReceiptDiscrepancyGetAttachmentAsync(importId, lineNumber, CurrentUser.UserId, cancellationToken);
            if (attachment == null) return NotFound();
            Response.Headers.CacheControl = "private, no-store";
            Response.Headers["X-Content-Type-Options"] = "nosniff";
            return File(Convert.FromBase64String(attachment.ImageBase64), attachment.ContentType);
        }
    }
}
