using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using UniversityPortal.API.Authorization;
using UniversityPortal.API.Data;
using UniversityPortal.API.Models;

namespace UniversityPortal.API.Controllers
{
    [ApiController]
    [Route("api/announcements")] // 👈 THIS defines the route
    public class AnnouncementsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        public AnnouncementsController(ApplicationDbContext context) => _context = context;

        public class CreateAnnouncementRequest
        {
            public string Title { get; set; } = string.Empty;
            public string Message { get; set; } = string.Empty;
            public string TargetRole { get; set; } = "all";
        }

        [HttpPost]
        [RoleRequirementFilter("superadmin,systemadmin")]
        public async Task<IActionResult> Create([FromBody] CreateAnnouncementRequest request)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Message))
                    return BadRequest(new { message = "Title and Message are required." });

                var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
                if (!Guid.TryParse(userIdStr, out var userId))
                    return BadRequest(new { message = "Invalid user token." });

                var profileExists = await _context.Profiles.AnyAsync(p => p.Id == userId);
                if (!profileExists)
                    return BadRequest(new { message = "Profile record not found for this admin." });

                var announcement = new Announcement
                {
                    Title = request.Title.Trim(),
                    Message = request.Message.Trim(),
                    TargetRole = request.TargetRole.ToLower(),
                    CreatedBy = userId,
                    CreatedAt = DateTime.UtcNow,
                    IsActive = true
                };

                _context.Announcements.Add(announcement);
                await _context.SaveChangesAsync();

                return Ok(new { message = "Announcement broadcasted successfully." });
            }
            catch (Exception ex)
            {
                var errorMsg = ex.InnerException?.Message ?? ex.Message;
                Console.WriteLine($"[ANNOUNCEMENT ERROR]: {errorMsg}");
                return StatusCode(500, new { message = "Database error", details = errorMsg });
            }
        }

        [HttpGet("my")]
        public async Task<IActionResult> GetMyAnnouncements()
        {
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
            if (!Guid.TryParse(userIdStr, out var userId)) return Unauthorized();

            var profile = await _context.Profiles.FindAsync(userId);
            if (profile == null) return Unauthorized();

            var roleString = profile.Role.ToString().ToLower();

            var announcements = await _context.Announcements
                .Include(a => a.Creator)
                .Where(a => a.IsActive && (a.TargetRole == "all" || a.TargetRole == roleString))
                .OrderByDescending(a => a.CreatedAt)
                .Take(10)
                .Select(a => new
                {
                    id = a.Id,
                    title = a.Title,
                    message = a.Message,
                    targetRole = a.TargetRole,
                    createdAt = a.CreatedAt,
                    creatorName = a.Creator != null ? a.Creator.FullName : "Admin"
                })
                .ToListAsync();

            return Ok(announcements);
        }
    }
}
