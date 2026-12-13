using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Server.Data;
using Server.Services;

namespace Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CvController : ControllerBase
    {
        private readonly ICvPdfGeneratorService _pdfGenerator;
        private readonly IFileService _fileService;
        private readonly AppDbContext _db;
        private readonly IMemoryCache _cache;

        public CvController(
            ICvPdfGeneratorService pdfGenerator,
            IFileService fileService,
            AppDbContext db,
            IMemoryCache cache)
        {
            _pdfGenerator = pdfGenerator;
            _fileService = fileService;
            _db = db;
            _cache = cache;
        }

        // GET: api/cv/download?lang=tr&inline=false
        [AllowAnonymous]
        [HttpGet("download")]
        public async Task<IActionResult> DownloadCv(
            [FromQuery] string lang = "en",
            [FromQuery] bool inline = false,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var (pdfBytes, fileName) = await _pdfGenerator.GenerateCvAsync(lang, cancellationToken);

                if (inline)
                {
                    Response.Headers.ContentDisposition = $"inline; filename=\"{fileName}\"";
                    return File(pdfBytes, "application/pdf");
                }

                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "CV PDF oluşturulurken bir hata oluştu.", detail = ex.Message });
            }
        }

        // POST: api/cv/publish?lang=tr
        // Optional helper: generates the PDF and uploads it to Supabase Storage, updating CvPdfUrl_*
        [Authorize]
        [HttpPost("publish")]
        public async Task<IActionResult> PublishCv(
            [FromQuery] string lang = "en",
            CancellationToken cancellationToken = default)
        {
            try
            {
                var normalized = (lang ?? "en").Trim().ToLowerInvariant();
                if (normalized is not ("tr" or "en" or "de"))
                {
                    return BadRequest(new { message = "Geçersiz dil kodu. Desteklenenler: tr, en, de" });
                }

                var profile = await _db.Profiles.FirstOrDefaultAsync(cancellationToken);
                if (profile == null)
                {
                    return NotFound(new { message = "Profil bulunamadı." });
                }

                var (pdfBytes, fileName) = await _pdfGenerator.GenerateCvAsync(normalized, cancellationToken);

                using var stream = new MemoryStream(pdfBytes);
                IFormFile formFile = new FormFile(stream, 0, pdfBytes.Length, "file", fileName)
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "application/pdf"
                };

                var oldUrl = normalized switch
                {
                    "tr" => profile.CvPdfUrl_TR,
                    "de" => profile.CvPdfUrl_DE,
                    _ => profile.CvPdfUrl_EN
                };

                var uploadedUrl = await _fileService.SaveFileAsync(formFile, "cv", oldUrl);

                if (normalized == "tr") profile.CvPdfUrl_TR = uploadedUrl;
                else if (normalized == "de") profile.CvPdfUrl_DE = uploadedUrl;
                else profile.CvPdfUrl_EN = uploadedUrl;

                await _db.SaveChangesAsync(cancellationToken);

                _cache.Remove("Profile_tr");
                _cache.Remove("Profile_en");
                _cache.Remove("Profile_de");

                return Ok(new { url = uploadedUrl, fileName });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "CV yayınlanırken bir hata oluştu.", detail = ex.Message });
            }
        }

        // PUT: api/cv/featured/project/{id}?featured=true
        [Authorize]
        [HttpPut("featured/project/{id}")]
        public async Task<IActionResult> SetProjectFeatured(
            string id,
            [FromQuery] bool featured = true,
            CancellationToken cancellationToken = default)
        {
            var project = await _db.Projects.FindAsync(new object[] { id }, cancellationToken);
            if (project == null) return NotFound(new { message = "Proje bulunamadı." });

            project.IsFeaturedInCv = featured;
            await _db.SaveChangesAsync(cancellationToken);

            _cache.Remove("Projects_tr");
            _cache.Remove("Projects_en");
            _cache.Remove("Projects_de");
            _cache.Remove($"Project_{id}_tr");
            _cache.Remove($"Project_{id}_en");
            _cache.Remove($"Project_{id}_de");

            return Ok(new { id = project.Id, isFeaturedInCv = project.IsFeaturedInCv });
        }

        // PUT: api/cv/featured/article/{id}?featured=true
        [Authorize]
        [HttpPut("featured/article/{id}")]
        public async Task<IActionResult> SetArticleFeatured(
            string id,
            [FromQuery] bool featured = true,
            CancellationToken cancellationToken = default)
        {
            var article = await _db.Articles.FindAsync(new object[] { id }, cancellationToken);
            if (article == null) return NotFound(new { message = "Makale bulunamadı." });

            article.IsFeaturedInCv = featured;
            await _db.SaveChangesAsync(cancellationToken);

            _cache.Remove("Articles_tr");
            _cache.Remove("Articles_en");
            _cache.Remove("Articles_de");
            _cache.Remove($"Article_{id}_tr");
            _cache.Remove($"Article_{id}_en");
            _cache.Remove($"Article_{id}_de");

            return Ok(new { id = article.Id, isFeaturedInCv = article.IsFeaturedInCv });
        }
    }
}
