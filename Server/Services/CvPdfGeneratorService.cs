using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Server.Data;
using Server.Models;

namespace Server.Services
{
    public interface ICvPdfGeneratorService
    {
        Task<(byte[] PdfBytes, string FileName)> GenerateCvAsync(string lang = "en", CancellationToken cancellationToken = default);
    }

    public class CvPdfGeneratorService : ICvPdfGeneratorService
    {
        private readonly AppDbContext _db;
        private static bool _fontsRegistered = false;
        private static readonly object _fontLock = new();

        public CvPdfGeneratorService(AppDbContext db)
        {
            _db = db;
            EnsureQuestPdfInitialized();
        }

        private static void EnsureQuestPdfInitialized()
        {
            if (_fontsRegistered) return;

            lock (_fontLock)
            {
                if (_fontsRegistered) return;

                QuestPDF.Settings.License = LicenseType.Community;

                var fontsDir = Path.Combine(AppContext.BaseDirectory, "Fonts");
                if (Directory.Exists(fontsDir))
                {
                    foreach (var fontFile in Directory.GetFiles(fontsDir, "*.ttf"))
                    {
                        using var stream = File.OpenRead(fontFile);
                        FontManager.RegisterFontFromStream(stream);
                    }
                }

                _fontsRegistered = true;
            }
        }

        public async Task<(byte[] PdfBytes, string FileName)> GenerateCvAsync(string lang = "en", CancellationToken cancellationToken = default)
        {
            var normalizedLang = NormalizeLang(lang);

            var profile = await _db.Profiles.AsNoTracking().FirstOrDefaultAsync(cancellationToken)
                ?? throw new KeyNotFoundException("Profil bulunamadı.");

            var featuredProjects = await _db.Projects.AsNoTracking()
                .Where(p => p.IsFeaturedInCv)
                .OrderBy(p => p.OrderIndex)
                .ToListAsync(cancellationToken);

            var skills = await _db.Skills.AsNoTracking()
                .OrderBy(s => s.OrderIndex)
                .ThenBy(s => s.Id)
                .Select(s => s.Name)
                .ToListAsync(cancellationToken);

            var techTags = await _db.TechTags.AsNoTracking()
                .OrderBy(t => t.Id)
                .Select(t => t.Name)
                .ToListAsync(cancellationToken);

            var allSkills = skills
                .Concat(techTags)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var cvData = ParseCvData(GetLocalizedCvText(profile, normalizedLang));
            var labels = GetLabels(normalizedLang);

            var name = (profile.Name ?? "Mehmet Çakmak").Trim();
            var title = GetLocalized(profile.Tag_TR, profile.Tag_EN, profile.Tag_DE, normalizedLang);
            var summary = GetLocalizedSummary(profile, normalizedLang);
            var location = GetLocalized(profile.CvLocation_TR, profile.CvLocation_EN, profile.CvLocation_DE, normalizedLang);

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginTop(28);
                    page.MarginBottom(26);
                    page.MarginHorizontal(36);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x
                        .FontFamily("Montserrat")
                        .FontSize(9.2f)
                        .LineHeight(1.32f)
                        .FontColor("#222222"));

                    page.Content().Column(col =>
                    {
                        // ================= HEADER =================
                        col.Item().AlignCenter().Text(ToUpperCulture(name, normalizedLang))
                            .FontSize(22)
                            .Bold()
                            .LetterSpacing(0.08f)
                            .FontColor("#111111");

                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            col.Item().PaddingTop(2).AlignCenter().Text(title)
                                .FontSize(11)
                                .Medium()
                                .FontColor("#444444");
                        }

                        // Contact & Links row
                        var contactItems = BuildContactItems(profile, location);
                        if (contactItems.Count > 0)
                        {
                            col.Item().PaddingTop(6).AlignCenter().Text(text =>
                            {
                                text.DefaultTextStyle(s => s.FontSize(8.3f).FontColor("#333333"));
                                for (int i = 0; i < contactItems.Count; i++)
                                {
                                    if (i > 0)
                                    {
                                        text.Span("   |   ").FontColor("#999999");
                                    }

                                    var item = contactItems[i];
                                    if (!string.IsNullOrWhiteSpace(item.Url))
                                    {
                                        text.Hyperlink(item.Label, item.Url).FontColor("#222222");
                                    }
                                    else
                                    {
                                        text.Span(item.Label);
                                    }
                                }
                            });
                        }

                        col.Item().PaddingTop(8).PaddingBottom(8).LineHorizontal(0.8f).LineColor("#CCCCCC");

                        // ================= ABOUT ME =================
                        if (!string.IsNullOrWhiteSpace(summary))
                        {
                            AddSectionHeader(col, labels.About);
                            col.Item().PaddingBottom(8).Text(summary).FontSize(9.1f).FontColor("#2A2A2A");
                            AddDivider(col);
                        }

                        // ================= EDUCATION =================
                        var educations = cvData.Educations ?? new List<CvEducationItem>();
                        if (educations.Count > 0)
                        {
                            AddSectionHeader(col, labels.Education);
                            foreach (var edu in educations)
                            {
                                col.Item().ShowEntire().PaddingBottom(6).Column(item =>
                                {
                                    item.Item().Text(edu.Title).Bold().FontSize(9.6f).FontColor("#111111");
                                    var meta = JoinNonEmpty(" | ", edu.Org, edu.Date);
                                    if (!string.IsNullOrWhiteSpace(meta))
                                    {
                                        item.Item().Text(meta).FontSize(8.6f).Medium().FontColor("#555555");
                                    }
                                    if (!string.IsNullOrWhiteSpace(edu.Desc))
                                    {
                                        item.Item().PaddingTop(1).Text(edu.Desc).FontSize(8.9f).FontColor("#2A2A2A");
                                    }
                                });
                            }
                            AddDivider(col);
                        }
                        else
                        {
                            var fallbackEdu = GetLocalized(profile.Education_TR, profile.Education_EN, profile.Education_DE, normalizedLang);
                            if (!string.IsNullOrWhiteSpace(fallbackEdu))
                            {
                                AddSectionHeader(col, labels.Education);
                                col.Item().PaddingBottom(8).Text(fallbackEdu).FontSize(9.1f).FontColor("#2A2A2A");
                                AddDivider(col);
                            }
                        }

                        // ================= EXPERIENCE =================
                        var experiences = cvData.Experiences ?? new List<CvExperienceItem>();
                        if (experiences.Count > 0)
                        {
                            AddSectionHeader(col, labels.Experience);
                            foreach (var exp in experiences)
                            {
                                col.Item().ShowEntire().PaddingBottom(7).Column(item =>
                                {
                                    item.Item().Text(exp.Title).Bold().FontSize(9.6f).FontColor("#111111");
                                    var meta = JoinNonEmpty(" | ", exp.Org, exp.Date);
                                    if (!string.IsNullOrWhiteSpace(meta))
                                    {
                                        item.Item().PaddingBottom(2).Text(meta).FontSize(8.6f).Medium().FontColor("#555555");
                                    }

                                    var bullets = (exp.Bullets ?? new List<string>())
                                        .Where(b => !string.IsNullOrWhiteSpace(b))
                                        .ToList();

                                    foreach (var bullet in bullets)
                                    {
                                        item.Item().PaddingLeft(4).PaddingBottom(1.5f).Row(row =>
                                        {
                                            row.ConstantItem(10).Text("•").Bold().FontColor("#444444");
                                            row.RelativeItem().Text(bullet.Trim()).FontSize(8.9f).FontColor("#2A2A2A");
                                        });
                                    }
                                });
                            }
                            AddDivider(col);
                        }

                        // ================= FEATURED PROJECTS =================
                        if (featuredProjects.Count > 0)
                        {
                            AddSectionHeader(col, labels.Projects);
                            foreach (var proj in featuredProjects)
                            {
                                var projTitle = GetLocalized(proj.Title_TR, proj.Title_EN, proj.Title_DE, normalizedLang);
                                var projDesc = GetLocalized(proj.Description_TR, proj.Description_EN, proj.Description_DE, normalizedLang);

                                col.Item().ShowEntire().PaddingBottom(7).Column(item =>
                                {
                                    item.Item().Row(row =>
                                    {
                                        row.RelativeItem().Text(t =>
                                        {
                                            t.Span(projTitle).Bold().FontSize(9.6f).FontColor("#111111");
                                            if (!string.IsNullOrWhiteSpace(proj.Tech))
                                            {
                                                t.Span($"  ({proj.Tech.Trim()})").FontSize(8.4f).Medium().FontColor("#555555");
                                            }
                                        });

                                        if (!string.IsNullOrWhiteSpace(proj.Date))
                                        {
                                            row.ConstantItem(85).AlignRight().Text(proj.Date).FontSize(8.4f).Medium().FontColor("#555555");
                                        }
                                    });

                                    if (!string.IsNullOrWhiteSpace(projDesc))
                                    {
                                        item.Item().PaddingTop(1.5f).Text(projDesc.Trim()).FontSize(8.9f).FontColor("#2A2A2A");
                                    }

                                    var hasRepo = IsValidHttpUrl(proj.RepoUrl);
                                    var hasDemo = IsValidHttpUrl(proj.DemoUrl);
                                    if (hasRepo || hasDemo)
                                    {
                                        item.Item().PaddingTop(1).Text(t =>
                                        {
                                            t.DefaultTextStyle(s => s.FontSize(8.2f).FontColor("#444444"));
                                            if (hasRepo)
                                            {
                                                t.Hyperlink($"GitHub: {CleanDisplayUrl(proj.RepoUrl)}", proj.RepoUrl).Underline();
                                            }
                                            if (hasRepo && hasDemo)
                                            {
                                                t.Span("   |   ").FontColor("#999999");
                                            }
                                            if (hasDemo)
                                            {
                                                t.Hyperlink($"Demo: {CleanDisplayUrl(proj.DemoUrl)}", proj.DemoUrl).Underline();
                                            }
                                        });
                                    }
                                });
                            }
                            AddDivider(col);
                        }

                        // ================= TECHNICAL SKILLS =================
                        if (allSkills.Count > 0)
                        {
                            AddSectionHeader(col, labels.Skills);
                            col.Item().PaddingBottom(8).Text(string.Join("  •  ", allSkills))
                                .FontSize(9.0f)
                                .FontColor("#2A2A2A");
                            AddDivider(col);
                        }

                        // ================= CERTIFICATES =================
                        var certificates = (cvData.Certificates ?? new List<CvCertificateItem>())
                            .Where(c => !string.IsNullOrWhiteSpace(c.Title))
                            .ToList();
                        if (certificates.Count > 0)
                        {
                            AddSectionHeader(col, labels.Certificates);
                            foreach (var cert in certificates)
                            {
                                col.Item().PaddingBottom(2).Row(row =>
                                {
                                    row.RelativeItem().Text(cert.Title).FontSize(8.9f).FontColor("#222222");
                                    if (!string.IsNullOrWhiteSpace(cert.Date))
                                    {
                                        row.ConstantItem(80).AlignRight().Text(cert.Date).FontSize(8.5f).FontColor("#555555");
                                    }
                                });
                            }
                            col.Item().PaddingBottom(6);
                            AddDivider(col);
                        }

                        // ================= VOLUNTEERING =================
                        var volunteering = (cvData.Volunteering ?? new List<CvVolunteeringItem>())
                            .Where(v => !string.IsNullOrWhiteSpace(v.Title))
                            .ToList();
                        if (volunteering.Count > 0)
                        {
                            AddSectionHeader(col, labels.Volunteering);
                            foreach (var vol in volunteering)
                            {
                                col.Item().ShowEntire().PaddingBottom(5).Column(item =>
                                {
                                    item.Item().Text(vol.Title).Bold().FontSize(9.3f).FontColor("#111111");
                                    var meta = JoinNonEmpty(" | ", vol.Org, vol.Date);
                                    if (!string.IsNullOrWhiteSpace(meta))
                                    {
                                        item.Item().Text(meta).FontSize(8.5f).Medium().FontColor("#555555");
                                    }
                                    if (!string.IsNullOrWhiteSpace(vol.Desc))
                                    {
                                        item.Item().PaddingTop(1).Text(vol.Desc).FontSize(8.8f).FontColor("#2A2A2A");
                                    }
                                });
                            }
                            AddDivider(col);
                        }

                        // ================= LANGUAGES =================
                        var languages = (cvData.Languages ?? new List<CvLanguageItem>())
                            .Where(l => !string.IsNullOrWhiteSpace(l.Name))
                            .ToList();
                        if (languages.Count > 0)
                        {
                            AddSectionHeader(col, labels.Languages);
                            var langLine = string.Join("   •   ", languages.Select(l =>
                                string.IsNullOrWhiteSpace(l.Level) ? l.Name : $"{l.Name} ({l.Level})"));
                            col.Item().Text(langLine).FontSize(9.0f).FontColor("#2A2A2A");
                        }
                    });
                });
            });

            var bytes = document.GeneratePdf();
            var safeName = SanitizeFileName(name);
            var fileName = $"{safeName}_CV_{normalizedLang.ToUpperInvariant()}.pdf";
            return (bytes, fileName);
        }

        private static void AddSectionHeader(ColumnDescriptor col, string title)
        {
            col.Item().PaddingBottom(4).Text(title)
                .FontSize(10.5f)
                .Bold()
                .LetterSpacing(0.08f)
                .FontColor("#111111");
        }

        private static void AddDivider(ColumnDescriptor col)
        {
            col.Item().PaddingBottom(7).LineHorizontal(0.5f).LineColor("#DDDDDD");
        }

        private static List<(string Label, string? Url)> BuildContactItems(ProfileEntity profile, string? location)
        {
            var items = new List<(string Label, string? Url)>();

            if (!string.IsNullOrWhiteSpace(profile.CvPhone))
                items.Add((profile.CvPhone.Trim(), null));

            if (!string.IsNullOrWhiteSpace(profile.CvEmail))
                items.Add((profile.CvEmail.Trim(), $"mailto:{profile.CvEmail.Trim()}"));

            if (!string.IsNullOrWhiteSpace(location))
                items.Add((location.Trim(), null));

            if (IsValidHttpUrl(profile.Github))
                items.Add((CleanDisplayUrl(profile.Github!), profile.Github!.Trim()));

            if (IsValidHttpUrl(profile.Linkedin))
                items.Add((CleanDisplayUrl(profile.Linkedin!), profile.Linkedin!.Trim()));

            return items;
        }

        private static string GetLocalizedSummary(ProfileEntity profile, string lang)
        {
            var custom = GetLocalized(profile.CvSummary_TR, profile.CvSummary_EN, profile.CvSummary_DE, lang);
            if (!string.IsNullOrWhiteSpace(custom)) return custom;
            return GetLocalized(profile.Bio_TR, profile.Bio_EN, profile.Bio_DE, lang);
        }

        private static string GetLocalizedCvText(ProfileEntity profile, string lang) => lang switch
        {
            "en" => profile.CvText_EN ?? profile.CvText_TR ?? "",
            "de" => profile.CvText_DE ?? profile.CvText_EN ?? profile.CvText_TR ?? "",
            _ => profile.CvText_TR ?? profile.CvText_EN ?? ""
        };

        private static string GetLocalized(string? tr, string? en, string? de, string lang)
        {
            var val = lang switch
            {
                "en" => en,
                "de" => de,
                _ => tr
            };
            return !string.IsNullOrWhiteSpace(val) ? val.Trim() : (!string.IsNullOrWhiteSpace(en) ? en.Trim() : (tr ?? "").Trim());
        }

        private static string NormalizeLang(string? lang)
        {
            var l = (lang ?? "en").Trim().ToLowerInvariant();
            return l is "tr" or "en" or "de" ? l : "en";
        }

        private static string ToUpperCulture(string input, string lang)
        {
            var culture = lang switch
            {
                "tr" => CultureInfo.GetCultureInfo("tr-TR"),
                "de" => CultureInfo.GetCultureInfo("de-DE"),
                _ => CultureInfo.InvariantCulture
            };
            return input.ToUpper(culture);
        }

        private static string JoinNonEmpty(string separator, params string?[] parts)
        {
            return string.Join(separator, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p!.Trim()));
        }

        private static bool IsValidHttpUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            return url.Trim().StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.Trim().StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private static string CleanDisplayUrl(string url)
        {
            var u = url.Trim();
            u = u.Replace("https://", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("http://", "", StringComparison.OrdinalIgnoreCase)
                 .Replace("www.", "", StringComparison.OrdinalIgnoreCase);
            return u.TrimEnd('/');
        }

        private static string SanitizeFileName(string name)
        {
            var map = new Dictionary<char, char>
            {
                ['ç'] = 'c', ['Ç'] = 'C', ['ğ'] = 'g', ['Ğ'] = 'G',
                ['ı'] = 'i', ['İ'] = 'I', ['ö'] = 'o', ['Ö'] = 'O',
                ['ş'] = 's', ['Ş'] = 'S', ['ü'] = 'u', ['Ü'] = 'U'
            };
            var chars = name.Select(c => map.TryGetValue(c, out var rep) ? rep : c).ToArray();
            var clean = System.Text.RegularExpressions.Regex.Replace(new string(chars), @"[^a-zA-Z0-9]+", "_").Trim('_');
            return string.IsNullOrWhiteSpace(clean) ? "Resume" : clean;
        }

        private static CvStructuredModel ParseCvData(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new CvStructuredModel();
            try
            {
                return JsonSerializer.Deserialize<CvStructuredModel>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                }) ?? new CvStructuredModel();
            }
            catch
            {
                return new CvStructuredModel();
            }
        }

        private static SectionLabels GetLabels(string lang) => lang switch
        {
            "tr" => new SectionLabels("HAKKIMDA", "EĞİTİM", "TECRÜBE", "ÖNE ÇIKAN PROJELER", "TEKNİK YETENEKLER", "SERTİFİKALAR", "GÖNÜLLÜLÜK", "YABANCI DİLLER"),
            "de" => new SectionLabels("ÜBER MICH", "AUSBILDUNG", "BERUFSERFAHRUNG", "AUSGEWÄHLTE PROJEKTE", "TECHNISCHE FÄHIGKEITEN", "ZERTIFIKATE", "FREIWILLIGE ARBEIT", "SPRACHEN"),
            _ => new SectionLabels("ABOUT ME", "EDUCATION", "EXPERIENCE", "FEATURED PROJECTS", "TECHNICAL SKILLS", "CERTIFICATES", "VOLUNTEERING", "LANGUAGES")
        };

        private record SectionLabels(
            string About,
            string Education,
            string Experience,
            string Projects,
            string Skills,
            string Certificates,
            string Volunteering,
            string Languages);

        private class CvStructuredModel
        {
            [JsonPropertyName("experiences")] public List<CvExperienceItem>? Experiences { get; set; }
            [JsonPropertyName("educations")] public List<CvEducationItem>? Educations { get; set; }
            [JsonPropertyName("certificates")] public List<CvCertificateItem>? Certificates { get; set; }
            [JsonPropertyName("volunteering")] public List<CvVolunteeringItem>? Volunteering { get; set; }
            [JsonPropertyName("languages")] public List<CvLanguageItem>? Languages { get; set; }
        }

        private class CvExperienceItem
        {
            public string Title { get; set; } = "";
            public string Org { get; set; } = "";
            public string Date { get; set; } = "";
            public List<string>? Bullets { get; set; }
        }

        private class CvEducationItem
        {
            public string Title { get; set; } = "";
            public string Org { get; set; } = "";
            public string Date { get; set; } = "";
            public string Desc { get; set; } = "";
        }

        private class CvCertificateItem
        {
            public string Title { get; set; } = "";
            public string Date { get; set; } = "";
        }

        private class CvVolunteeringItem
        {
            public string Title { get; set; } = "";
            public string Org { get; set; } = "";
            public string Date { get; set; } = "";
            public string Desc { get; set; } = "";
        }

        private class CvLanguageItem
        {
            public string Name { get; set; } = "";
            public string Level { get; set; } = "";
            public int Percentage { get; set; }
        }
    }
}
