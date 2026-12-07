import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AgentService } from './core/agent.service';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  selector: 'app-root',
  templateUrl: './app.html',
})
export class App {
  protected readonly agent = inject(AgentService);
  protected readonly knownAgents = ['agent-001', 'agent-002', 'agent-003'];

  protected changeAgent(event: Event): void {
    this.agent.setAgentId((event.target as HTMLInputElement).value);
  }
}
