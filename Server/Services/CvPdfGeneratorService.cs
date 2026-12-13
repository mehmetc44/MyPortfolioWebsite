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

        private const string PhoneSvg = "<svg viewBox=\"0 0 24 24\" fill=\"#222222\" xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M6.62 10.79a15.05 15.05 0 0 0 6.59 6.59l2.2-2.2a1 1 0 0 1 1.01-.24c1.12.37 2.33.57 3.58.57a1 1 0 0 1 1 1V20a1 1 0 0 1-1 1C10.61 21 3 13.39 3 4a1 1 0 0 1 1-1h3.5a1 1 0 0 1 1 1c0 1.25.2 2.46.57 3.58a1 1 0 0 1-.25 1.01l-2.2 2.2z\"/></svg>";
        private const string MailSvg = "<svg viewBox=\"0 0 24 24\" fill=\"#222222\" xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M20 4H4a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2zm0 4-8 5-8-5V6l8 5 8-5v2z\"/></svg>";
        private const string PinSvg = "<svg viewBox=\"0 0 24 24\" fill=\"#222222\" xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M12 2C8.13 2 5 5.13 5 9c0 5.25 7 13 7 13s7-7.75 7-13c0-3.87-3.13-7-7-7zm0 9.5a2.5 2.5 0 1 1 0-5 2.5 2.5 0 0 1 0 5z\"/></svg>";

        public CvPdfGeneratorService(AppDbContext db)
        {
            _db = db;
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
            EnsureQuestPdfInitialized();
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

            var articles = await _db.Articles.AsNoTracking()
                .Where(a => !a.IsDraft)
                .OrderBy(a => a.OrderIndex)
                .Take(4)
                .ToListAsync(cancellationToken);

            var allSkillItems = skills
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

            var educations = cvData.Educations ?? new List<CvEducationItem>();
            var fallbackEdu = GetLocalized(profile.Education_TR, profile.Education_EN, profile.Education_DE, normalizedLang);
            var hasEducation = educations.Count > 0 || !string.IsNullOrWhiteSpace(fallbackEdu);

            var languages = (cvData.Languages ?? new List<CvLanguageItem>())
                .Where(l => !string.IsNullOrWhiteSpace(l.Name))
                .ToList();
            var hasLanguages = languages.Count > 0;

            var experiences = cvData.Experiences ?? new List<CvExperienceItem>();
            var volunteering = (cvData.Volunteering ?? new List<CvVolunteeringItem>())
                .Where(v => !string.IsNullOrWhiteSpace(v.Title))
                .ToList();
            var certificates = (cvData.Certificates ?? new List<CvCertificateItem>())
                .Where(c => !string.IsNullOrWhiteSpace(c.Title))
                .ToList();

            var contactItems = BuildPrimaryContactItems(profile, location);
            var socialItems = BuildSocialLinks(profile);

            var document = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.MarginTop(40);
                    page.MarginBottom(38);
                    page.MarginHorizontal(50);
                    page.PageColor(Colors.White);
                    page.DefaultTextStyle(x => x
                        .FontFamily("Montserrat")
                        .FontSize(9.6f)
                        .LineHeight(1.40f)
                        .FontColor("#222222"));

                    page.Content().Column(col =>
                    {
                        // ================= HEADER =================
                        col.Item().AlignCenter().Text(ToUpperCulture(name, normalizedLang))
                            .FontSize(25)
                            .Bold()
                            .LetterSpacing(0.06f)
                            .FontColor("#1F1F1F");

                        if (!string.IsNullOrWhiteSpace(title))
                        {
                            col.Item().PaddingTop(2).AlignCenter().Text(title)
                                .FontSize(12.5f)
                                .FontColor("#333333");
                        }

                        if (contactItems.Count > 0)
                        {
                            col.Item().PaddingTop(8).AlignCenter().Row(row =>
                            {
                                row.Spacing(18);
                                foreach (var item in contactItems)
                                {
                                    row.AutoItem().Row(cell =>
                                    {
                                        cell.Spacing(5);
                                        cell.AutoItem().AlignMiddle().Width(10).Height(10).Svg(item.Svg);
                                        if (!string.IsNullOrWhiteSpace(item.Url))
                                        {
                                            cell.AutoItem().AlignMiddle().Hyperlink(item.Url).Text(item.Label)
                                                .FontSize(8.8f).FontColor("#333333");
                                        }
                                        else
                                        {
                                            cell.AutoItem().AlignMiddle().Text(item.Label)
                                                .FontSize(8.8f).FontColor("#333333");
                                        }
                                    });
                                }
                            });
                        }

                        col.Item().PaddingTop(10).PaddingBottom(12).LineHorizontal(0.9f).LineColor("#555555");

                        bool needsDivider = false;

                        // ================= 1. ABOUT ME =================
                        if (!string.IsNullOrWhiteSpace(summary))
                        {
                            AddSectionHeader(col, labels.About);
                            col.Item().Text(summary).FontSize(9.6f).LineHeight(1.42f).FontColor("#222222");
                            needsDivider = true;
                        }

                        // ================= 2. EDUCATION =================
                        if (hasEducation)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Education);
                            RenderEducationItems(col, educations, fallbackEdu, normalizedLang);
                            needsDivider = true;
                        }

                        // ================= 3. LANGUAGES =================
                        if (hasLanguages)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Languages);
                            var langLine = string.Join("   •   ", languages.Select(FormatLanguageItem));
                            col.Item().Text(langLine).FontSize(9.4f).FontColor("#222222");
                            needsDivider = true;
                        }

                        // ================= 3. EXPERIENCE =================
                        if (experiences.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Experience);

                            foreach (var exp in experiences)
                            {
                                col.Item().ShowEntire().PaddingBottom(10).Column(item =>
                                {
                                    item.Item().Text(exp.Title).Bold().FontSize(10f).FontColor("#1A1A1A");
                                    var meta = JoinNonEmpty(" | ", exp.Org, exp.Date);
                                    if (!string.IsNullOrWhiteSpace(meta))
                                    {
                                        item.Item().PaddingBottom(3).Text(meta).FontSize(8.9f).FontColor("#666666");
                                    }

                                    var bullets = (exp.Bullets ?? new List<string>())
                                        .Where(b => !string.IsNullOrWhiteSpace(b))
                                        .Select(b => b.Trim())
                                        .ToList();

                                    if (bullets.Count == 1)
                                    {
                                        item.Item().Text(bullets[0]).FontSize(9.3f).LineHeight(1.38f).FontColor("#222222");
                                    }
                                    else
                                    {
                                        foreach (var bullet in bullets)
                                        {
                                            item.Item().PaddingLeft(4).PaddingBottom(2).Row(row =>
                                            {
                                                row.ConstantItem(10).Text("•").Bold().FontColor("#333333");
                                                row.RelativeItem().Text(bullet).FontSize(9.3f).LineHeight(1.38f).FontColor("#222222");
                                            });
                                        }
                                    }
                                });
                            }

                            needsDivider = true;
                        }

                        // ================= 4. SKILLS =================
                        if (allSkillItems.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Skills);

                            var categorized = new List<(string Category, string Values)>();
                            var uncategorized = new List<string>();

                            foreach (var item in allSkillItems)
                            {
                                var colonIdx = item.IndexOf(':');
                                if (colonIdx > 0 && colonIdx < item.Length - 1)
                                {
                                    categorized.Add((item[..colonIdx].Trim(), item[(colonIdx + 1)..].Trim()));
                                }
                                else
                                {
                                    uncategorized.Add(item);
                                }
                            }

                            foreach (var cat in categorized)
                            {
                                col.Item().PaddingBottom(3).Text(t =>
                                {
                                    t.Span($"{cat.Category}: ").Bold().FontSize(9.3f).FontColor("#1A1A1A");
                                    t.Span(cat.Values).FontSize(9.3f).FontColor("#222222");
                                });
                            }

                            if (uncategorized.Count > 0)
                            {
                                col.Item().Text(string.Join(", ", uncategorized))
                                    .FontSize(9.3f)
                                    .LineHeight(1.42f)
                                    .FontColor("#222222");
                            }

                            needsDivider = true;
                        }

                        // ================= 5. VOLUNTEER WORK =================
                        if (volunteering.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Volunteering);

                            foreach (var vol in volunteering)
                            {
                                col.Item().ShowEntire().PaddingBottom(8).Column(item =>
                                {
                                    item.Item().Text(vol.Title).Bold().FontSize(9.8f).FontColor("#1A1A1A");
                                    var meta = JoinNonEmpty(" | ", vol.Org, vol.Date);
                                    if (!string.IsNullOrWhiteSpace(meta))
                                    {
                                        item.Item().PaddingBottom(2).Text(meta).FontSize(8.8f).FontColor("#666666");
                                    }
                                    if (!string.IsNullOrWhiteSpace(vol.Desc))
                                    {
                                        item.Item().Text(vol.Desc.Trim()).FontSize(9.2f).LineHeight(1.38f).FontColor("#222222");
                                    }
                                });
                            }

                            needsDivider = true;
                        }

                        // ================= 6. PORTFOLIO (FEATURED PROJECTS) =================
                        if (featuredProjects.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Projects);

                            foreach (var proj in featuredProjects)
                            {
                                var projTitle = GetLocalized(proj.Title_TR, proj.Title_EN, proj.Title_DE, normalizedLang);
                                var projDesc = GetLocalized(proj.Description_TR, proj.Description_EN, proj.Description_DE, normalizedLang);

                                col.Item().ShowEntire().PaddingBottom(9).Column(item =>
                                {
                                    var hasRepo = IsValidHttpUrl(proj.RepoUrl);
                                    var hasDemo = IsValidHttpUrl(proj.DemoUrl);

                                    item.Item().PaddingBottom(2).Row(row =>
                                    {
                                        row.RelativeItem().Text(projTitle).Bold().FontSize(10f).FontColor("#1A1A1A");

                                        if (hasRepo || hasDemo)
                                        {
                                            row.AutoItem().AlignRight().Text(t =>
                                            {
                                                t.DefaultTextStyle(s => s.FontSize(8.3f).FontColor("#555555"));
                                                if (hasRepo)
                                                {
                                                    t.Hyperlink("GitHub", proj.RepoUrl).Underline();
                                                }
                                                if (hasRepo && hasDemo)
                                                {
                                                    t.Span(" | ").FontColor("#999999");
                                                }
                                                if (hasDemo)
                                                {
                                                    t.Hyperlink("Demo", proj.DemoUrl).Underline();
                                                }
                                            });
                                        }
                                    });

                                    if (!string.IsNullOrWhiteSpace(projDesc))
                                    {
                                        var parts = projDesc
                                            .Split(new[] { '\n', ';' }, StringSplitOptions.RemoveEmptyEntries)
                                            .Select(s => s.Trim().TrimStart('•', '-', '*').Trim())
                                            .Where(s => !string.IsNullOrWhiteSpace(s))
                                            .ToList();

                                        foreach (var part in parts)
                                        {
                                            item.Item().PaddingLeft(4).PaddingBottom(2).Row(row =>
                                            {
                                                row.ConstantItem(10).Text("•").Bold().FontColor("#333333");
                                                row.RelativeItem().Text(part).FontSize(9.2f).LineHeight(1.38f).FontColor("#222222");
                                            });
                                        }
                                    }

                                    if (!string.IsNullOrWhiteSpace(proj.Tech))
                                    {
                                        item.Item().PaddingTop(1).Text($"Tech: {proj.Tech.Trim()}")
                                            .FontSize(8.3f)
                                            .FontColor("#666666");
                                    }
                                });
                            }

                            needsDivider = true;
                        }

                        // ================= 7. CERTIFICATES =================
                        if (certificates.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Certificates);

                            foreach (var cert in certificates)
                            {
                                col.Item().PaddingBottom(3).Row(row =>
                                {
                                    row.RelativeItem().Text(cert.Title).FontSize(9.2f).FontColor("#222222");
                                    if (!string.IsNullOrWhiteSpace(cert.Date))
                                    {
                                        row.ConstantItem(80).AlignRight().Text(cert.Date).FontSize(8.6f).FontColor("#666666");
                                    }
                                });
                            }

                            needsDivider = true;
                        }

                        // ================= 8. TECHNICAL WRITING =================
                        if (articles.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Articles);

                            foreach (var art in articles)
                            {
                                var artTitle = GetLocalized(art.Title_TR, art.Title_EN, art.Title_DE, normalizedLang);
                                if (string.IsNullOrWhiteSpace(artTitle)) continue;

                                var articleUrl = $"https://mehmetcakmak.online/blog/{art.Id}";
                                col.Item().PaddingBottom(5).Row(row =>
                                {
                                    row.RelativeItem().Row(left =>
                                    {
                                        left.ConstantItem(10).Text("•").Bold().FontColor("#111111");
                                        left.RelativeItem().Text(artTitle).SemiBold().FontSize(9.5f).FontColor("#111111");
                                    });
                                    row.AutoItem().PaddingLeft(12).AlignMiddle()
                                        .Hyperlink(articleUrl)
                                        .Text(labels.ReadArticle)
                                        .SemiBold()
                                        .FontSize(8.5f)
                                        .FontColor("#1A1A1A")
                                        .Underline();
                                });
                            }

                            needsDivider = true;
                        }

                        // ================= 9. LINKS =================
                        if (socialItems.Count > 0)
                        {
                            if (needsDivider) AddDivider(col);
                            AddSectionHeader(col, labels.Links);

                            for (int i = 0; i < socialItems.Count; i += 2)
                            {
                                var leftLink = socialItems[i];
                                var hasRight = i + 1 < socialItems.Count;
                                var rightLink = hasRight ? socialItems[i + 1] : default;
                                var isLastRow = i + 2 >= socialItems.Count;

                                col.Item().PaddingBottom(isLastRow ? 0 : 4).Row(row =>
                                {
                                    row.Spacing(24);
                                    row.RelativeItem().Text(t =>
                                    {
                                        t.Span($"{leftLink.Label}: ").SemiBold().FontSize(9.2f).FontColor("#111111");
                                        t.Hyperlink(leftLink.DisplayUrl, leftLink.Url).FontSize(9.2f).FontColor("#222222").Underline();
                                    });

                                    if (hasRight)
                                    {
                                        row.RelativeItem().Text(t =>
                                        {
                                            t.Span($"{rightLink.Label}: ").SemiBold().FontSize(9.2f).FontColor("#111111");
                                            t.Hyperlink(rightLink.DisplayUrl, rightLink.Url).FontSize(9.2f).FontColor("#222222").Underline();
                                        });
                                    }
                                    else
                                    {
                                        row.RelativeItem();
                                    }
                                });
                            }
                        }
                    });
                });
            });

            var bytes = document.GeneratePdf();
            var safeName = SanitizeFileName(name);
            var fileName = $"{safeName}_CV_{normalizedLang.ToUpperInvariant()}.pdf";
            return (bytes, fileName);
        }

        private static void RenderEducationItems(ColumnDescriptor col, List<CvEducationItem> educations, string fallbackEdu, string lang)
        {
            if (educations.Count >= 2)
            {
                for (int i = 0; i < educations.Count; i += 2)
                {
                    var leftEdu = educations[i];
                    var rightEdu = i + 1 < educations.Count ? educations[i + 1] : null;
                    var isLastRow = i + 2 >= educations.Count;

                    col.Item().ShowEntire().PaddingBottom(isLastRow ? 0 : 8).Row(row =>
                    {
                        row.Spacing(24);
                        row.RelativeItem().Column(c => RenderSingleEducation(c, leftEdu, lang));
                        if (rightEdu != null)
                        {
                            row.RelativeItem().Column(c => RenderSingleEducation(c, rightEdu, lang));
                        }
                        else
                        {
                            row.RelativeItem();
                        }
                    });
                }
            }
            else if (educations.Count == 1)
            {
                col.Item().ShowEntire().Column(c => RenderSingleEducation(c, educations[0], lang));
            }
            else if (!string.IsNullOrWhiteSpace(fallbackEdu))
            {
                col.Item().Text(fallbackEdu).FontSize(9.4f).FontColor("#222222");
            }
        }

        private static void RenderSingleEducation(ColumnDescriptor item, CvEducationItem edu, string lang)
        {
            item.Item().Text(edu.Title).Bold().FontSize(9.8f).FontColor("#1A1A1A");
            var meta = JoinNonEmpty(" | ", edu.Org, edu.Date);
            if (!string.IsNullOrWhiteSpace(meta))
            {
                item.Item().Text(meta).FontSize(8.8f).FontColor("#666666");
            }
            if (!string.IsNullOrWhiteSpace(edu.Desc))
            {
                item.Item().PaddingTop(1).Text(FormatEducationDesc(edu.Desc, lang)).FontSize(8.8f).FontColor("#333333");
            }
        }

        private static string FormatEducationDesc(string desc, string lang)
        {
            var trimmed = desc.Trim();
            var normalizedNumber = trimmed.Replace(',', '.');
            if (decimal.TryParse(normalizedNumber, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var val))
            {
                if (val <= 4.0m)
                {
                    var label = lang == "en" ? "GPA" : (lang == "de" ? "Note" : "GANO");
                    return $"{label}: {trimmed} / 4.00";
                }
                if (val <= 100.0m)
                {
                    var label = lang == "en" ? "Grade" : (lang == "de" ? "Abschlussnote" : "Diploma Notu");
                    return $"{label}: {trimmed} / 100";
                }
            }
            return trimmed;
        }

        private static void AddSectionHeader(ColumnDescriptor col, string title)
        {
            col.Item().PaddingBottom(6).Text(title)
                .FontSize(11.2f)
                .Bold()
                .LetterSpacing(0.08f)
                .FontColor("#1A1A1A");
        }

        private static void AddDivider(ColumnDescriptor col)
        {
            col.Item().PaddingTop(8).PaddingBottom(11).LineHorizontal(0.75f).LineColor("#7A7A7A");
        }

        private static List<(string Label, string? Url, string Svg)> BuildPrimaryContactItems(ProfileEntity profile, string? location)
        {
            var items = new List<(string Label, string? Url, string Svg)>();

            if (!string.IsNullOrWhiteSpace(profile.CvPhone))
                items.Add((profile.CvPhone.Trim(), null, PhoneSvg));

            if (!string.IsNullOrWhiteSpace(profile.CvEmail))
                items.Add((profile.CvEmail.Trim(), $"mailto:{profile.CvEmail.Trim()}", MailSvg));

            if (!string.IsNullOrWhiteSpace(location))
                items.Add((location.Trim(), null, PinSvg));

            return items;
        }

        private static List<(string Label, string DisplayUrl, string Url)> BuildSocialLinks(ProfileEntity profile)
        {
            var items = new List<(string Label, string DisplayUrl, string Url)>();

            if (IsValidHttpUrl(profile.Github))
                items.Add(("GitHub", CleanDisplayUrl(profile.Github!), profile.Github!.Trim()));

            if (IsValidHttpUrl(profile.Linkedin))
                items.Add(("LinkedIn", CleanDisplayUrl(profile.Linkedin!), profile.Linkedin!.Trim()));

            items.Add(("Website", "mehmetcakmak.online", "https://mehmetcakmak.online"));

            if (IsValidHttpUrl(profile.Medium))
                items.Add(("Medium", CleanDisplayUrl(profile.Medium!), profile.Medium!.Trim()));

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
            "tr" => new SectionLabels(
                "HAKKIMDA",
                "EĞİTİM",
                "TECRÜBE",
                "ÖNE ÇIKAN PROJELER",
                "TEKNİK YETENEKLER",
                "SERTİFİKALAR",
                "GÖNÜLLÜLÜK VE TOPLULUK",
                "YABANCI DİLLER",
                "TEKNİK YAZILAR",
                "Makaleyi Oku",
                "BAĞLANTILAR"),
            "de" => new SectionLabels(
                "ÜBER MICH",
                "AUSBILDUNG",
                "BERUFSERFAHRUNG",
                "PROJEKTE",
                "TECHNISCHE FÄHIGKEITEN",
                "ZERTIFIKATE",
                "FREIWILLIGE ARBEIT",
                "SPRACHEN",
                "FACHARTIKEL",
                "Artikel lesen",
                "LINKS"),
            _ => new SectionLabels(
                "ABOUT ME",
                "EDUCATION",
                "EXPERIENCE",
                "PORTFOLIO",
                "SKILLS",
                "CERTIFICATES",
                "VOLUNTEER WORK & COMMUNITY INVOLVEMENT",
                "LANGUAGES",
                "TECHNICAL WRITING",
                "Read Article",
                "LINKS")
        };

        private record SectionLabels(
            string About,
            string Education,
            string Experience,
            string Projects,
            string Skills,
            string Certificates,
            string Volunteering,
            string Languages,
            string Articles,
            string ReadArticle,
            string Links);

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
            public string? Exam { get; set; }
            public string? Score { get; set; }
            public int Percentage { get; set; }
        }

        private static string FormatLanguageItem(CvLanguageItem lang)
        {
            var examPart = JoinNonEmpty(": ", lang.Exam, lang.Score);
            var details = JoinNonEmpty(" · ", lang.Level, examPart);
            return string.IsNullOrWhiteSpace(details) ? lang.Name : $"{lang.Name} ({details})";
        }
    }
}
