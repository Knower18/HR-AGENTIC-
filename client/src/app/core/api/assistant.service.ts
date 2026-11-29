import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AskRequest,
  AskResponse,
  ChatRequest,
  ChatResponse,
  ConfirmActionResponse,
  ConversationDetail,
  ConversationDto,
  PendingActionDto,
} from '../models';

@Injectable({ providedIn: 'root' })
export class AssistantService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/assistant';

  /** Pure RAG: answer + citations, no tools. `context` lets the chat page render errors inline. */
  ask(request: AskRequest, context?: HttpContext): Observable<AskResponse> {
    return this.http.post<AskResponse>(`${this.base}/ask`, request, { context });
  }

  /** Agent: may call tools and propose a pending action requiring confirmation. */
  chat(request: ChatRequest, context?: HttpContext): Observable<ChatResponse> {
    return this.http.post<ChatResponse>(`${this.base}/chat`, request, { context });
  }

  conversations(): Observable<ConversationDto[]> {
    return this.http.get<ConversationDto[]>(`${this.base}/conversations`);
  }

  conversation(id: string): Observable<ConversationDetail> {
    return this.http.get<ConversationDetail>(`${this.base}/conversations/${id}`);
  }

  confirmAction(id: string): Observable<ConfirmActionResponse> {
    return this.http.post<ConfirmActionResponse>(`${this.base}/actions/${id}/confirm`, {});
  }

  cancelAction(id: string): Observable<PendingActionDto> {
    return this.http.post<PendingActionDto>(`${this.base}/actions/${id}/cancel`, {});
  }
}
