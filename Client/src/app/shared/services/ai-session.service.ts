import { Injectable } from '@angular/core';
import { BehaviorSubject } from 'rxjs';
import { DataService } from './data.service';

export type AiProvider = 'deepseek' | 'openrouter' | 'nvidia';

export interface AiProviderInfo {
  id: AiProvider;
  label: string;
  defaultModel: string;
  placeholder: string;
}

export interface AiSessionConfig {
  provider: AiProvider;
  apiKey: string;
  model: string;
  isVerified: boolean;
}

export const AI_PROVIDERS: AiProviderInfo[] = [
  {
    id: 'deepseek',
    label: 'DeepSeek',
    defaultModel: 'deepseek-chat',
    placeholder: 'sk-...'
  },
  {
    id: 'openrouter',
    label: 'OpenRouter',
    defaultModel: 'google/gemini-2.5-flash',
    placeholder: 'sk-or-v1-...'
  },
  {
    id: 'nvidia',
    label: 'NVIDIA NIM',
    defaultModel: 'meta/llama-3.3-70b-instruct',
    placeholder: 'nvapi-...'
  }
];

@Injectable({
  providedIn: 'root'
})
export class AiSessionService {
  private readonly storageKey = 'admin_ai_session';

  private configSubject = new BehaviorSubject<AiSessionConfig | null>(this.loadFromSession());
  public config$ = this.configSubject.asObservable();

  private connectModalOpenSubject = new BehaviorSubject<boolean>(false);
  public connectModalOpen$ = this.connectModalOpenSubject.asObservable();

  private pendingModalResolver: ((connected: boolean) => void) | null = null;

  constructor(private dataService: DataService) {}

  get config(): AiSessionConfig | null {
    return this.configSubject.value;
  }

  get isConnected(): boolean {
    const cfg = this.configSubject.value;
    return !!(cfg && cfg.isVerified && cfg.apiKey);
  }

  getProviderLabel(provider: AiProvider): string {
    return AI_PROVIDERS.find(p => p.id === provider)?.label || provider;
  }

  setVerifiedConfig(provider: AiProvider, apiKey: string, model: string): void {
    const next: AiSessionConfig = {
      provider,
      apiKey: apiKey.trim(),
      model: model.trim(),
      isVerified: true
    };
    if (typeof window !== 'undefined' && window.sessionStorage) {
      sessionStorage.setItem(this.storageKey, JSON.stringify(next));
    }
    this.configSubject.next(next);
  }

  clear(): void {
    if (typeof window !== 'undefined' && window.sessionStorage) {
      sessionStorage.removeItem(this.storageKey);
    }
    this.configSubject.next(null);
  }

  openConnectModal(): Promise<boolean> {
    if (this.pendingModalResolver) {
      this.pendingModalResolver(false);
    }
    this.connectModalOpenSubject.next(true);
    return new Promise<boolean>(resolve => {
      this.pendingModalResolver = resolve;
    });
  }

  closeConnectModal(connected: boolean): void {
    this.connectModalOpenSubject.next(false);
    if (this.pendingModalResolver) {
      const resolver = this.pendingModalResolver;
      this.pendingModalResolver = null;
      resolver(connected);
    }
  }

  async testConnection(
    provider: AiProvider,
    apiKey: string,
    model: string
  ): Promise<{ ok: boolean; message: string; model?: string }> {
    try {
      const res = await fetch(`${this.dataService.apiBaseUrl}/api/ai/test`, {
        method: 'POST',
        headers: this.dataService.getAuthHeaders(true),
        body: JSON.stringify({ provider, apiKey: apiKey.trim(), model: model.trim() })
      });

      const data = await res.json().catch(() => ({}));
      if (res.ok && data?.ok) {
        return {
          ok: true,
          message: data.message || 'Bağlantı başarılı.',
          model: data.model || model
        };
      }

      return {
        ok: false,
        message: data?.message || `Bağlantı başarısız (HTTP ${res.status}).`
      };
    } catch {
      return {
        ok: false,
        message: 'Sunucuya ulaşılamadı.'
      };
    }
  }

  async translate<T>(
    context: 'cv' | 'profile' | 'project' | 'article',
    targetLang: 'en' | 'de',
    payload: T
  ): Promise<{ ok: boolean; data?: T; error?: string; cancelled?: boolean }> {
    if (!this.isConnected) {
      const connected = await this.openConnectModal();
      if (!connected) {
        return { ok: false, cancelled: true };
      }
    }

    const cfg = this.configSubject.value;
    if (!cfg) {
      return { ok: false, error: 'AI bağlantısı bulunamadı.' };
    }

    try {
      const res = await fetch(`${this.dataService.apiBaseUrl}/api/ai/translate`, {
        method: 'POST',
        headers: this.dataService.getAuthHeaders(true),
        body: JSON.stringify({
          provider: cfg.provider,
          apiKey: cfg.apiKey,
          model: cfg.model,
          context,
          targetLang,
          payload
        })
      });

      const body = await res.json().catch(() => ({}));
      if (res.ok && body?.ok && body?.data) {
        return { ok: true, data: body.data as T };
      }

      return {
        ok: false,
        error: body?.message || `Çeviri başarısız (HTTP ${res.status}).`
      };
    } catch {
      return {
        ok: false,
        error: 'Çeviri isteği sırasında sunucuya ulaşılamadı.'
      };
    }
  }

  private loadFromSession(): AiSessionConfig | null {
    if (typeof window === 'undefined' || !window.sessionStorage) return null;
    try {
      const raw = sessionStorage.getItem(this.storageKey);
      if (!raw) return null;
      const parsed = JSON.parse(raw);
      if (parsed && parsed.provider && parsed.apiKey && parsed.isVerified) {
        return parsed as AiSessionConfig;
      }
    } catch {
      // ignore corrupted session entry
    }
    return null;
  }
}
