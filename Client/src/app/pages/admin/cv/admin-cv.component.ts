import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DataService, RawProfile, RawProject, RawArticle } from '../../../shared/services/data.service';
import { AiSessionService } from '../../../shared/services/ai-session.service';
import { 
  CvStructuredData, 
  CvItemExperience, 
  CvItemEducation, 
  CvItemCertificate, 
  CvItemVolunteering, 
  CvItemLanguage 
} from '../../../shared/models/profile.model';

@Component({
  selector: 'app-admin-cv',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './admin-cv.component.html',
  styleUrls: ['../admin.component.css']
})
export class AdminCvComponent implements OnInit {
  profile: RawProfile | null = null;
  activeFormTab: 'tr' | 'en' | 'de' = 'tr';
  isUploading = { tr: false, en: false, de: false };
  isSaving = false;
  isGeneratingPdf = false;
  isTranslating = false;
  savedNotice = '';
  errorNotice = '';

  openSections: Record<string, boolean> = {
    experiences: true,
    educations: true,
    certificates: false,
    volunteering: false,
    languages: false,
    featured: true
  };

  projects: RawProject[] = [];
  articles: RawArticle[] = [];

  toggleSection(key: string) {
    this.openSections[key] = !this.openSections[key];
  }

  cvTR: CvStructuredData = { experiences: [], educations: [], certificates: [], volunteering: [], languages: [] };
  cvEN: CvStructuredData = { experiences: [], educations: [], certificates: [], volunteering: [], languages: [] };
  cvDE: CvStructuredData = { experiences: [], educations: [], certificates: [], volunteering: [], languages: [] };

  // Drag & Drop state — her section için ayrı
  drag: Record<string, { dragIndex: number | null, dragOverIndex: number | null }> = {
    experiences:   { dragIndex: null, dragOverIndex: null },
    educations:    { dragIndex: null, dragOverIndex: null },
    certificates:  { dragIndex: null, dragOverIndex: null },
    volunteering:  { dragIndex: null, dragOverIndex: null },
    languages:     { dragIndex: null, dragOverIndex: null },
  };

  constructor(private dataService: DataService, private aiSession: AiSessionService) {}

  async translateFromTr() {
    if (!this.profile || this.activeFormTab === 'tr' || this.isTranslating) return;

    const targetLang = this.activeFormTab;
    this.savedNotice = '';
    this.errorNotice = '';
    this.isTranslating = true;

    const payload = {
      cvSummary: this.profile.cvSummary_TR || '',
      cv: this.cvTR
    };

    const res = await this.aiSession.translate('cv', targetLang, payload);
    this.isTranslating = false;

    if (res.cancelled) return;

    if (!res.ok || !res.data || !res.data.cv) {
      this.errorNotice = res.error || 'Çeviri sırasında bir hata oluştu.';
      return;
    }

    const translatedCv: CvStructuredData = {
      experiences: Array.isArray(res.data.cv.experiences) ? res.data.cv.experiences : [],
      educations: Array.isArray(res.data.cv.educations) ? res.data.cv.educations : [],
      certificates: Array.isArray(res.data.cv.certificates) ? res.data.cv.certificates : [],
      volunteering: Array.isArray(res.data.cv.volunteering) ? res.data.cv.volunteering : [],
      languages: Array.isArray(res.data.cv.languages) ? res.data.cv.languages : []
    };

    if (targetLang === 'en') {
      this.cvEN = translatedCv;
      if (typeof res.data.cvSummary === 'string') {
        this.profile.cvSummary_EN = res.data.cvSummary;
      }
    } else {
      this.cvDE = translatedCv;
      if (typeof res.data.cvSummary === 'string') {
        this.profile.cvSummary_DE = res.data.cvSummary;
      }
    }

    this.savedNotice = `${targetLang.toUpperCase()} çevirisi tamamlandı, kontrol edip Özgeçmişi Kaydet'e basın.`;
    setTimeout(() => { this.savedNotice = ''; }, 5000);
  }

  async ngOnInit() {
    await Promise.all([
      this.loadProfile(),
      this.loadFeaturedSources()
    ]);
  }

  async loadFeaturedSources() {
    const [projs, arts] = await Promise.all([
      this.dataService.getRawProjects(),
      this.dataService.getRawArticles()
    ]);
    this.projects = projs;
    this.articles = arts.filter(a => !a.isDraft);
  }

  get selectedFeaturedCount(): number {
    return this.projects.filter(p => p.isFeaturedInCv).length +
           this.articles.filter(a => a.isFeaturedInCv).length;
  }

  async toggleProjectCv(proj: RawProject) {
    const next = !proj.isFeaturedInCv;
    proj.isFeaturedInCv = next;
    const ok = await this.dataService.setProjectCvFeatured(proj.id, next);
    if (!ok) {
      proj.isFeaturedInCv = !next;
      this.errorNotice = 'Proje seçimi güncellenemedi.';
    }
  }

  async toggleArticleCv(art: RawArticle) {
    const next = !art.isFeaturedInCv;
    art.isFeaturedInCv = next;
    const ok = await this.dataService.setArticleCvFeatured(art.id, next);
    if (!ok) {
      art.isFeaturedInCv = !next;
      this.errorNotice = 'Makale seçimi güncellenemedi.';
    }
  }

  async loadProfile() {
    const raw = await this.dataService.getRawProfile();
    if (raw) {
      this.profile = raw;
      this.cvTR = this.parseCvData(raw.cvText_TR);
      this.cvEN = this.parseCvData(raw.cvText_EN);
      this.cvDE = this.parseCvData(raw.cvText_DE);
    }
  }

  parseCvData(jsonStr?: string): CvStructuredData {
    const defaultData: CvStructuredData = { experiences: [], educations: [], certificates: [], volunteering: [], languages: [] };
    if (!jsonStr) return defaultData;
    try {
      const parsed = JSON.parse(jsonStr);
      return {
        experiences: parsed.experiences || [],
        educations: parsed.educations || [],
        certificates: parsed.certificates || [],
        volunteering: parsed.volunteering || [],
        languages: parsed.languages || []
      };
    } catch (e) {
      console.error("Failed to parse CV JSON", e);
      return defaultData;
    }
  }

  get currentCv(): CvStructuredData {
    if (this.activeFormTab === 'tr') return this.cvTR;
    if (this.activeFormTab === 'en') return this.cvEN;
    return this.cvDE;
  }

  // --- List Item Addition & Removal Methods ---

  addExperience() {
    this.openSections['experiences'] = true;
    this.currentCv.experiences.push({ title: '', org: '', date: '', bullets: [''] });
    this.openCardEdit('experiences', this.currentCv.experiences.length - 1);
  }

  removeExperience(index: number) {
    this.currentCv.experiences.splice(index, 1);
    this.closeCardEdit();
  }

  addBullet(exp: CvItemExperience) {
    exp.bullets.push('');
  }

  removeBullet(exp: CvItemExperience, index: number) {
    exp.bullets.splice(index, 1);
  }

  addEducation() {
    this.openSections['educations'] = true;
    this.currentCv.educations.push({ title: '', org: '', date: '', desc: '' });
    this.openCardEdit('educations', this.currentCv.educations.length - 1);
  }

  removeEducation(index: number) {
    this.currentCv.educations.splice(index, 1);
    this.closeCardEdit();
  }

  addCertificate() {
    this.openSections['certificates'] = true;
    this.currentCv.certificates.push({ title: '', date: '' });
    this.openCardEdit('certificates', this.currentCv.certificates.length - 1);
  }

  removeCertificate(index: number) {
    this.currentCv.certificates.splice(index, 1);
    this.closeCardEdit();
  }

  addVolunteering() {
    this.openSections['volunteering'] = true;
    this.currentCv.volunteering.push({ title: '', org: '', date: '', desc: '' });
    this.openCardEdit('volunteering', this.currentCv.volunteering.length - 1);
  }

  removeVolunteering(index: number) {
    this.currentCv.volunteering.splice(index, 1);
    this.closeCardEdit();
  }

  addLanguage() {
    this.openSections['languages'] = true;
    this.currentCv.languages.push({ name: '', level: '', exam: '', score: '' });
    this.openCardEdit('languages', this.currentCv.languages.length - 1);
  }

  removeLanguage(index: number) {
    this.currentCv.languages.splice(index, 1);
    this.closeCardEdit();
  }

  trackByFn(index: any, item: any) {
    return index;
  }

  // ── Card Edit Mode & Drag-Drop Handlers ──────────────────────
  editingCard: { section: string; index: number } | null = null;

  isEditingCard(section: string, index: number): boolean {
    return this.editingCard?.section === section && this.editingCard?.index === index;
  }

  openCardEdit(section: string, index: number) {
    this.editingCard = { section, index };
  }

  closeCardEdit() {
    this.editingCard = null;
  }

  onSectionDragStart(event: DragEvent, section: string, index: number) {
    if (this.isEditingCard(section, index)) {
      event.preventDefault();
      return;
    }
    this.drag[section].dragIndex = index;
  }

  onSectionDragOver(event: DragEvent, section: string, index: number) {
    event.preventDefault();
    this.drag[section].dragOverIndex = index;
  }

  onSectionDragLeave(section: string) {
    this.drag[section].dragOverIndex = null;
  }

  onSectionDrop(event: DragEvent, section: string, dropIndex: number) {
    event.preventDefault();
    const from = this.drag[section].dragIndex;
    if (from === null || from === dropIndex) {
      this.drag[section].dragIndex = null;
      this.drag[section].dragOverIndex = null;
      return;
    }

    const arr = (this.currentCv as any)[section] as any[];
    const moved = arr.splice(from, 1)[0];
    arr.splice(dropIndex, 0, moved);

    this.drag[section].dragIndex = null;
    this.drag[section].dragOverIndex = null;
  }

  onSectionDragEnd(section: string) {
    this.drag[section].dragIndex = null;
    this.drag[section].dragOverIndex = null;
  }

  isDragging(section: string, index: number): boolean {
    return this.drag[section].dragIndex === index;
  }

  isDragOver(section: string, index: number): boolean {
    return this.drag[section].dragOverIndex === index && this.drag[section].dragIndex !== null;
  }

  // --- PDF CV File Uploader ---
  async onFileSelected(event: any, lang: 'tr' | 'en' | 'de') {
    const file = event.target.files[0];
    if (!file || !this.profile) return;

    this.isUploading[lang] = true;
    let oldUrl = '';
    if (lang === 'tr') oldUrl = this.profile.cvPdfUrl_TR || '';
    else if (lang === 'en') oldUrl = this.profile.cvPdfUrl_EN || '';
    else if (lang === 'de') oldUrl = this.profile.cvPdfUrl_DE || '';

    const uploadedUrl = await this.dataService.uploadCv(file, oldUrl);
    this.isUploading[lang] = false;

    if (uploadedUrl) {
      if (lang === 'tr') this.profile.cvPdfUrl_TR = uploadedUrl;
      else if (lang === 'en') this.profile.cvPdfUrl_EN = uploadedUrl;
      else if (lang === 'de') this.profile.cvPdfUrl_DE = uploadedUrl;
      
      // Auto-save the CV profile to ensure the database is updated with the new PDF URL
      await this.saveCv();
    } else {
      this.errorNotice = 'PDF dosyası yüklenirken bir hata oluştu.';
    }
  }

  getLivePdfUrl(lang: 'tr' | 'en' | 'de', inline = false): string {
    return `${this.dataService.apiBaseUrl}/api/cv/download?lang=${lang}&inline=${inline}`;
  }

  async openOrDownloadPdf(lang: 'tr' | 'en' | 'de', inline: boolean) {
    this.errorNotice = '';
    this.isGeneratingPdf = true;
    const res = await this.dataService.fetchCvPdf(lang, inline);
    this.isGeneratingPdf = false;
    if (!res.ok) {
      this.errorNotice = res.error || 'PDF oluşturulamadı.';
    }
  }

  // --- Save Changes ---
  async saveCv() {
    if (!this.profile) return;

    this.isSaving = true;
    this.savedNotice = '';
    this.errorNotice = '';

    // Stringify structured arrays back to JSON columns
    this.profile.cvText_TR = JSON.stringify(this.cvTR);
    this.profile.cvText_EN = JSON.stringify(this.cvEN);
    this.profile.cvText_DE = JSON.stringify(this.cvDE);

    const ok = await this.dataService.saveRawProfile(this.profile);
    this.isSaving = false;

    if (ok) {
      this.savedNotice = 'Özgeçmiş bilgileri kaydedildi.';
      await this.dataService.loadDataFromServer();
      setTimeout(() => { this.savedNotice = ''; }, 3000);
    } else {
      this.errorNotice = 'Kaydedilirken bir sunucu hatası oluştu.';
    }
  }
}
