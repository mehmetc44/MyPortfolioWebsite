using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Server.Data;
using Server.Models;

namespace Server.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TechTagsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IMemoryCache _cache;
        private const string TechTagsCacheKey = "TechTags_all";

        public TechTagsController(AppDbContext context, IMemoryCache cache)
        {
            _context = context;
            _cache = cache;
        }

        // GET: api/techtags
        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> GetTechTags()
        {
            if (!_cache.TryGetValue(TechTagsCacheKey, out List<TechTagEntity>? tags))
            {
                tags = await _context.TechTags.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
                _cache.Set(TechTagsCacheKey, tags, TimeSpan.FromMinutes(30));
            }
            return Ok(tags);
        }

        // POST: api/techtags
        [HttpPost]
        public async Task<IActionResult> CreateTechTag([FromBody] TechTagEntity tag)
        {
            if (tag == null || string.IsNullOrWhiteSpace(tag.Name))
            {
                return BadRequest("Geçersiz teknoloji etiketi verisi.");
            }

            _context.TechTags.Add(tag);
            await _context.SaveChangesAsync();
            _cache.Remove(TechTagsCacheKey);
            return CreatedAtAction(nameof(GetTechTags), new { id = tag.Id }, tag);
        }

        // PUT: api/techtags/{id}
        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateTechTag(int id, [FromBody] TechTagEntity updatedTag)
        {
            if (updatedTag == null || id != updatedTag.Id)
            {
                return BadRequest("ID uyuşmazlığı.");
            }

            var existing = await _context.TechTags.FindAsync(id);
            if (existing == null)
            {
                return NotFound("Teknoloji etiketi bulunamadı.");
            }

            existing.Name = updatedTag.Name;

            _context.Entry(existing).State = EntityState.Modified;
            await _context.SaveChangesAsync();
            _cache.Remove(TechTagsCacheKey);

            return Ok(existing);
        }

        // DELETE: api/techtags/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteTechTag(int id)
        {
            var tag = await _context.TechTags.FindAsync(id);
            if (tag == null)
            {
                return NotFound("Teknoloji etiketi bulunamadı.");
            }

            _context.TechTags.Remove(tag);
            await _context.SaveChangesAsync();
            _cache.Remove(TechTagsCacheKey);

            return NoContent();
        }
    }
}
