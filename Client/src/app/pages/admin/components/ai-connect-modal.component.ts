import { Component, OnDestroy, OnInit } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AI_PROVIDERS, AiProvider, AiSessionService } from '../../../shared/services/ai-session.service';

@Component({
  selector: 'app-ai-connect-modal',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styleUrls: ['../admin.component.css'],
  template: `
    <div class="admin-modal-backdrop" *ngIf="isOpen" (click)="cancel()">
      <div class="admin-modal-dialog glass-card" style="max-width: 520px;" (click)="$event.stopPropagation()">
        <div class="admin-modal-header">
          <div>
            <h4 class="admin-card-title">AI Çeviri Bağlantısı</h4>
            <p class="admin-card-subtitle">Sağlayıcı seçin, API anahtarınızı girin ve bağlantıyı doğrulayın.</p>
          </div>
          <button type="button" class="btn btn-secondary" style="padding: 6px 12px; font-size: 0.84rem;" (click)="cancel()">✕</button>
        </div>

        <form (ngSubmit)="verifyAndConnect()" class="contact-form">
          <div class="form-group">
            <label>Sağlayıcı</label>
            <div class="lang-pill-group" style="width: 100%; justify-content: space-between;">
              <button type="button"
                      *ngFor="let p of providers"
                      class="lang-pill"
                      style="flex: 1;"
                      [class.active]="selectedProvider === p.id"
                      (click)="onProviderChange(p.id)">
                {{ p.label }}
              </button>
            </div>
          </div>

          <div class="form-group">
            <label for="aiModelInput">Model</label>
            <input type="text"
                   id="aiModelInput"
                   name="aiModel"
                   [(ngModel)]="model"
                   required
                   placeholder="Model adı">
          </div>

          <div class="form-group">
            <label for="aiKeyInput">API Key</label>
            <div style="position: relative; display: flex; align-items: center; width: 100%;">
              <input [type]="showKey ? 'text' : 'password'"
                     id="aiKeyInput"
                     name="aiApiKey"
                     [(ngModel)]="apiKey"
                     required
                     [placeholder]="currentPlaceholder"
                     style="width: 100%; padding-right: 48px; box-sizing: border-box;">
              <button type="button"
                      (click)="showKey = !showKey"
                      style="position: absolute; right: 12px; background: none; border: none; color: var(--text-muted); cursor: pointer; font-size: 0.78rem; font-weight: 700;">
                {{ showKey ? 'Gizle' : 'Göster' }}
              </button>
            </div>
          </div>

          <p style="font-size: 0.8rem; color: var(--text-muted); margin: 4px 0 12px;">
            Anahtar veritabanına veya sunucuya kaydedilmez; yalnızca bu tarayıcı oturumunda tutulur ve çıkışta silinir.
          </p>

          <div *ngIf="errorMessage"
               style="margin-bottom: 12px; padding: 10px 12px; border-radius: 10px; background: rgba(239, 68, 68, 0.1); border: 1px solid rgba(239, 68, 68, 0.25); color: #ef4444; font-size: 0.85rem; font-weight: 600;">
            {{ errorMessage }}
          </div>

          <div *ngIf="successMessage"
               style="margin-bottom: 12px; padding: 10px 12px; border-radius: 10px; background: rgba(16, 185, 129, 0.1); border: 1px solid rgba(16, 185, 129, 0.25); color: #10b981; font-size: 0.85rem; font-weight: 600;">
            {{ successMessage }}
          </div>

          <div style="display: flex; justify-content: flex-end; gap: 10px; margin-top: 8px;">
            <button type="button" class="btn btn-secondary" (click)="cancel()" [disabled]="isTesting">İptal</button>
            <button type="submit" class="btn btn-primary" [disabled]="isTesting || !apiKey.trim()">
              {{ isTesting ? 'Bağlantı Test Ediliyor...' : 'Bağlan ve Doğrula' }}
            </button>
          </div>
        </form>
      </div>
    </div>
  `
})
export class AiConnectModalComponent implements OnInit, OnDestroy {
  providers = AI_PROVIDERS;
  isOpen = false;
  selectedProvider: AiProvider = 'deepseek';
  model = 'deepseek-chat';
  apiKey = '';
  showKey = false;

  isTesting = false;
  errorMessage = '';
  successMessage = '';

  private sub = new Subscription();

  constructor(private aiSession: AiSessionService) {}

  ngOnInit() {
    this.sub.add(
      this.aiSession.connectModalOpen$.subscribe(open => {
        this.isOpen = open;
        if (open) {
          this.errorMessage = '';
          this.successMessage = '';
          const existing = this.aiSession.config;
          if (existing) {
            this.selectedProvider = existing.provider;
            this.model = existing.model;
            this.apiKey = existing.apiKey;
          }
        }
      })
    );
  }

  ngOnDestroy() {
    this.sub.unsubscribe();
  }

  get currentPlaceholder(): string {
    return this.providers.find(p => p.id === this.selectedProvider)?.placeholder || 'API key';
  }

  onProviderChange(provider: AiProvider) {
    this.selectedProvider = provider;
    const meta = this.providers.find(p => p.id === provider);
    if (meta) {
      this.model = meta.defaultModel;
    }
    this.errorMessage = '';
    this.successMessage = '';
  }

  cancel() {
    if (this.isTesting) return;
    this.aiSession.closeConnectModal(false);
  }

  async verifyAndConnect() {
    if (!this.apiKey.trim() || this.isTesting) return;

    this.isTesting = true;
    this.errorMessage = '';
    this.successMessage = '';

    const result = await this.aiSession.testConnection(
      this.selectedProvider,
      this.apiKey,
      this.model
    );

    this.isTesting = false;

    if (result.ok) {
      const usedModel = result.model || this.model;
      this.aiSession.setVerifiedConfig(this.selectedProvider, this.apiKey, usedModel);
      this.successMessage = result.message;
      setTimeout(() => {
        this.aiSession.closeConnectModal(true);
      }, 350);
    } else {
      this.errorMessage = result.message;
    }
  }
}
