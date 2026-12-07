import { Injectable, signal } from '@angular/core';

export const DEFAULT_AGENT_ID = 'agent-001';
const STORAGE_KEY = 'northgate.agentId';
const MAX_LENGTH = 100;

/** Current Agent_Id sent in X-Agent-Id (single agent role, no authentication). */
@Injectable({ providedIn: 'root' })
export class AgentService {
  private readonly current = signal<string>(this.load());
  readonly agentId = this.current.asReadonly();

  setAgentId(value: string): void {
    const trimmed = value.trim().slice(0, MAX_LENGTH);
    const next = trimmed.length > 0 ? trimmed : DEFAULT_AGENT_ID;
    this.current.set(next);
    try {
      localStorage.setItem(STORAGE_KEY, next);
    } catch {
      // Storage unavailable (private mode): keep the in-memory value.
    }
  }

  private load(): string {
    try {
      const stored = localStorage.getItem(STORAGE_KEY)?.trim();
      return stored ? stored.slice(0, MAX_LENGTH) : DEFAULT_AGENT_ID;
    } catch {
      return DEFAULT_AGENT_ID;
    }
  }
}
