import { Component } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AdminProfileComponent } from '../profile/admin-profile.component';
import { AdminCvComponent } from '../cv/admin-cv.component';
import { AdminSkillsComponent } from '../skills/admin-skills.component';

@Component({
  selector: 'app-admin-profile-cv',
  standalone: true,
  imports: [CommonModule, AdminProfileComponent, AdminCvComponent, AdminSkillsComponent],
  styleUrls: ['../admin.component.css'],
  template: `
    <div class="modal-tabs" style="margin-bottom: 24px;">
      <button type="button" class="modal-tab-btn" [class.active]="activeSubTab === 'identity'" (click)="activeSubTab = 'identity'">
        Kimlik & Linkler
      </button>
      <button type="button" class="modal-tab-btn" [class.active]="activeSubTab === 'cv'" (click)="activeSubTab = 'cv'">
        Özgeçmiş
      </button>
      <button type="button" class="modal-tab-btn" [class.active]="activeSubTab === 'skills'" (click)="activeSubTab = 'skills'">
        Yetenekler
      </button>
    </div>

    <app-admin-profile *ngIf="activeSubTab === 'identity'"></app-admin-profile>
    <app-admin-cv *ngIf="activeSubTab === 'cv'"></app-admin-cv>
    <app-admin-skills *ngIf="activeSubTab === 'skills'"></app-admin-skills>
  `
})
export class AdminProfileCvComponent {
  activeSubTab: 'identity' | 'cv' | 'skills' = 'identity';
}
