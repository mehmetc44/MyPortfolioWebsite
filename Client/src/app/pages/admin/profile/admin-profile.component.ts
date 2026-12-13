import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DataService, RawProfile } from '../../../shared/services/data.service';
import { AiSessionService } from '../../../shared/services/ai-session.service';

@Component({
  selector: 'app-admin-profile',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './admin-profile.component.html',
  styleUrls: ['../admin.component.css']
})
export class AdminProfileComponent implements OnInit {
  profile: RawProfile | null = null;
  activeFormTab: 'tr' | 'en' | 'de' = 'tr';
  isUploading = false;
  isSaving = false;
  isTranslating = false;
  savedNotice = '';
  errorNotice = '';

  constructor(private dataService: DataService, private aiSession: AiSessionService) {}

  ngOnInit() {
    this.loadProfile();
  }

  async loadProfile() {
    this.profile = await this.dataService.getRawProfile();
  }

  async saveProfile() {
    if (!this.profile) return;
    this.isSaving = true;
    this.savedNotice = '';
    this.errorNotice = '';

    const ok = await this.dataService.saveRawProfile(this.profile);
    this.isSaving = false;

    if (ok) {
      this.savedNotice = 'Profil bilgileri kaydedildi.';
      await this.loadProfile();
      setTimeout(() => { this.savedNotice = ''; }, 3000);
    } else {
      this.errorNotice = 'Profil kaydedilirken bir hata oluştu.';
    }
  }

  async translateFromTr() {
    if (!this.profile || this.activeFormTab === 'tr' || this.isTranslating) return;

    const targetLang = this.activeFormTab;
    this.savedNotice = '';
    this.errorNotice = '';
    this.isTranslating = true;

    const payload = {
      tag: this.profile.tag_TR || '',
      job: this.profile.job_TR || '',
      location: this.profile.cvLocation_TR || '',
      motto: this.profile.motto_TR || '',
      bio: this.profile.bio_TR || ''
    };

    const res = await this.aiSession.translate('profile', targetLang, payload);
    this.isTranslating = false;

    if (res.cancelled) return;

    if (!res.ok || !res.data) {
      this.errorNotice = res.error || 'Çeviri sırasında bir hata oluştu.';
      return;
    }

    if (targetLang === 'en') {
      this.profile.tag_EN = res.data.tag ?? this.profile.tag_EN;
      this.profile.job_EN = res.data.job ?? this.profile.job_EN;
      this.profile.cvLocation_EN = res.data.location ?? this.profile.cvLocation_EN;
      this.profile.motto_EN = res.data.motto ?? this.profile.motto_EN;
      this.profile.bio_EN = res.data.bio ?? this.profile.bio_EN;
    } else {
      this.profile.tag_DE = res.data.tag ?? this.profile.tag_DE;
      this.profile.job_DE = res.data.job ?? this.profile.job_DE;
      this.profile.cvLocation_DE = res.data.location ?? this.profile.cvLocation_DE;
      this.profile.motto_DE = res.data.motto ?? this.profile.motto_DE;
      this.profile.bio_DE = res.data.bio ?? this.profile.bio_DE;
    }

    this.savedNotice = `${targetLang.toUpperCase()} çevirisi tamamlandı, kontrol edip Kaydet'e basın.`;
    setTimeout(() => { this.savedNotice = ''; }, 5000);
  }

  async onFileSelected(event: any) {
    if (!this.profile) return;
    const file = event.target.files[0];
    if (file) {
      this.isUploading = true;
      const oldUrl = this.profile.avatarUrl;
      const uploadedPath = await this.dataService.uploadAvatar(file, oldUrl);
      this.isUploading = false;

      if (uploadedPath) {
        this.profile.avatarUrl = uploadedPath;
      } else {
        this.errorNotice = 'Görsel yüklenirken sunucu hatası oluştu.';
      }
    }
  }
}
