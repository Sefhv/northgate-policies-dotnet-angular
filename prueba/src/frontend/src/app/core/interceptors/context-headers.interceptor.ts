import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { AgentService } from '../agent.service';

/** Adds X-Agent-Id and a fresh X-Correlation-Id to every request (CONTRACT-2, CONTRACT-5, NFR1-8). */
export const contextHeadersInterceptor: HttpInterceptorFn = (req, next) => {
  const agent = inject(AgentService);
  return next(
    req.clone({
      setHeaders: {
        'X-Agent-Id': agent.agentId(),
        'X-Correlation-Id': crypto.randomUUID(),
      },
    }),
  );
};
