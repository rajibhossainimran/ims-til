using System.Text.Json;
using IMS.API.Attributes;
using IMS.Application.Common.Exceptions;
using IMS.Application.Features.Imports;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Administration
{
    [ApiController]
    [Route("api/imports")]
    [Authorize]
    [RequirePermission(PermissionModules.DataImport, PermissionActions.Create)]
    public class ImportsController : ControllerBase
    {
        private const int MaxRequestBytes = 6 * 1024 * 1024;

        private readonly IMediator _mediator;
        public ImportsController(IMediator mediator) => _mediator = mediator;

        public class ImportForm
        {
            public IFormFile File { get; set; } = null!;
            public bool WithStock { get; set; }
            public int Year { get; set; }
            public int Month { get; set; }
            public bool AcceptExistingStock { get; set; }

            /// <summary>JSON object: sheet line to category id.</summary>
            public string? Categories { get; set; }
        }

        /// <summary>Reads and checks the sheet. Nothing is saved.</summary>
        [HttpPost("stock/preview")]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<IActionResult> Preview(IFormFile file) =>
            Ok(new { success = true, data = await _mediator.Send(new PreviewStockImportQuery { Content = await BytesAsync(file) }) });

        [HttpPost("stock")]
        [RequestSizeLimit(MaxRequestBytes)]
        public async Task<IActionResult> Import([FromForm] ImportForm form)
        {
            Dictionary<int, long>? categories;
            try
            {
                categories = string.IsNullOrEmpty(form.Categories) ? [] : JsonSerializer.Deserialize<Dictionary<int, long>>(form.Categories);
            }
            catch (JsonException)
            {
                throw new BadRequestException("The categories are not valid.");
            }

            var result = await _mediator.Send(new ImportStockCommand
            {
                Content = await BytesAsync(form.File),
                WithStock = form.WithStock,
                Year = form.Year,
                Month = form.Month,
                AcceptExistingStock = form.AcceptExistingStock,
                Categories = categories ?? []
            });
            return Ok(new { success = true, message = "Imported", data = result });
        }

        private static async Task<byte[]> BytesAsync(IFormFile file)
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            return stream.ToArray();
        }
    }
}
