import { Component, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { DataService, RawProfile } from '../../../shared/services/data.service';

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
  savedNotice = '';
  errorNotice = '';

  constructor(private dataService: DataService) {}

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
