import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterRenderEffect,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatChipsModule } from '@angular/material/chips';
import { MatExpansionModule } from '@angular/material/expansion';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatListModule } from '@angular/material/list';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TextFieldModule } from '@angular/cdk/text-field';
import { AssistantService } from '../../core/api/assistant.service';
import { AuthService } from '../../core/auth.service';
import { skipErrorSnackbar } from '../../core/error.interceptor';
import {
  Citation,
  ConversationDto,
  PendingActionDto,
  SecurityFlag,
  SecurityFlagType,
  ToolCallInfo,
} from '../../core/models';
import { ToastService } from '../../core/toast.service';
import { getProblem, problemMessage } from '../../core/utils/problem.util';
import { SimpleMarkdownPipe } from '../../shared/simple-markdown.pipe';

type Mode = 'chat' | 'ask';

/** Local view model: one bubble in the thread (server DTOs are mapped into this). */
export interface ChatBubble {
  id: string;
  role: 'user' | 'assistant' | 'system';
  content: string;
  createdAt: string;
  citations: Citation[];
  securityFlags: SecurityFlag[];
  toolCalls: ToolCallInfo[];
  pendingAction: PendingActionDto | null;
  insufficientInformation: boolean;
  conflictDetected: boolean;
  conflictExplanation: string | null;
  /** true when the bubble is a client-side error (API unreachable, 503...). */
  isError: boolean;
  /** Set while a confirm/cancel call is running for this bubble's pending action. */
  actionBusy: boolean;
}

const SECURITY_LABELS: Record<SecurityFlagType, string> = {
  PromptInjectionSuspected: 'Prompt injection suspected',
  UnauthorizedDocumentRequest: 'Unauthorized document request',
  CrossUserAccessAttempt: 'Cross-user access attempt',
};

const EXAMPLES_EMPLOYEE = [
  'How many annual leave days do I have left?',
  'What is the sick leave policy?',
  'Request 2 days of annual leave next Monday and Tuesday',
  'Can I work remotely two days a week?',
];

const EXAMPLES_HR = [
  'Summarise the annual leave policy',
  'What does the handbook say about attendance?',
  'Which documents cover remote work?',
  'How many annual leave days do I have left?',
];

let bubbleSeq = 0;
function nextId(prefix: string): string {
  bubbleSeq += 1;
  return `${prefix}-${Date.now()}-${bubbleSeq}`;
}

/**
 * Chat page. "Chat" mode talks to the agent (POST /assistant/chat): tools, pending actions that
 * need confirmation, "How I answered" tool trace. "Ask" mode is pure RAG (POST /assistant/ask):
 * answer + citations plus the insufficient-information / conflict signals, nothing persisted.
 */
@Component({
  selector: 'app-assistant',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatChipsModule,
    MatTooltipModule,
    MatExpansionModule,
    MatFormFieldModule,
    MatInputModule,
    MatListModule,
    MatProgressSpinnerModule,
    TextFieldModule,
    SimpleMarkdownPipe,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './assistant.component.html',
  styleUrl: './assistant.component.scss',
})
export class AssistantComponent {
  private readonly api = inject(AssistantService);
  private readonly auth = inject(AuthService);
  private readonly toast = inject(ToastService);

  private readonly thread = viewChild<ElementRef<HTMLElement>>('thread');

  readonly user = this.auth.currentUser;
  readonly examples = computed(() => (this.auth.isHr() ? EXAMPLES_HR : EXAMPLES_EMPLOYEE));

  readonly mode = signal<Mode>('chat');
  readonly input = new FormControl('', { nonNullable: true });

  readonly conversations = signal<ConversationDto[]>([]);
  readonly conversationsLoading = signal(true);
  readonly conversationsError = signal<string | null>(null);
  readonly activeConversationId = signal<string | null>(null);

  readonly messages = signal<ChatBubble[]>([]);
  readonly threadLoading = signal(false);
  readonly sending = signal(false);
  readonly sidebarOpen = signal(true);

  readonly canSend = computed(() => !this.sending() && !this.threadLoading());
  readonly isEmpty = computed(() => this.messages().length === 0 && !this.threadLoading());

  constructor() {
    this.loadConversations();
    // Keep the thread scrolled to the newest message.
    afterRenderEffect(() => {
      this.messages();
      this.sending();
      const el = this.thread()?.nativeElement;
      if (el) {
        el.scrollTop = el.scrollHeight;
      }
    });
  }

  // ---------- conversations ----------

  loadConversations(): void {
    this.conversationsLoading.set(true);
    this.conversationsError.set(null);
    this.api.conversations().subscribe({
      next: (list) => {
        this.conversations.set(list);
        this.conversationsLoading.set(false);
      },
      error: (err: unknown) => {
        this.conversationsError.set(problemMessage(err));
        this.conversationsLoading.set(false);
      },
    });
  }

  newConversation(): void {
    this.activeConversationId.set(null);
    this.messages.set([]);
    this.mode.set('chat');
  }

  openConversation(conversation: ConversationDto): void {
    if (this.activeConversationId() === conversation.id) {
      return;
    }
    this.activeConversationId.set(conversation.id);
    this.mode.set('chat');
    this.threadLoading.set(true);
    this.messages.set([]);
    this.api.conversation(conversation.id).subscribe({
      next: (detail) => {
        this.messages.set(
          detail.messages.map((m) => ({
            ...this.emptyBubble(m.role, m.content),
            id: m.id,
            createdAt: m.createdAt,
            citations: m.citations ?? [],
          })),
        );
        this.threadLoading.set(false);
      },
      error: () => this.threadLoading.set(false),
    });
  }

  // ---------- sending ----------

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      this.send();
    }
  }

  useExample(text: string): void {
    this.input.setValue(text);
    this.send();
  }

  send(): void {
    const text = this.input.value.trim();
    if (!text || !this.canSend()) {
      return;
    }
    this.input.setValue('');
    this.messages.update((list) => [...list, this.emptyBubble('user', text)]);
    this.sending.set(true);

    if (this.mode() === 'ask') {
      this.api.ask({ question: text }, skipErrorSnackbar()).subscribe({
        next: (res) => {
          this.messages.update((list) => [
            ...list,
            {
              ...this.emptyBubble('assistant', res.answer),
              citations: res.citations ?? [],
              securityFlags: res.securityFlags ?? [],
              insufficientInformation: res.insufficientInformation,
              conflictDetected: res.conflictDetected,
              conflictExplanation: res.conflictExplanation,
            },
          ]);
          this.sending.set(false);
        },
        error: (err: unknown) => this.pushError(err),
      });
      return;
    }

    const isNew = !this.activeConversationId();
    this.api.chat({ message: text, conversationId: this.activeConversationId() }, skipErrorSnackbar()).subscribe({
      next: (res) => {
        this.activeConversationId.set(res.conversationId);
        this.messages.update((list) => [
          ...list,
          {
            ...this.emptyBubble('assistant', res.reply),
            id: res.messageId || nextId('a'),
            citations: res.citations ?? [],
            securityFlags: res.securityFlags ?? [],
            toolCalls: res.toolCalls ?? [],
            pendingAction: res.pendingAction,
            insufficientInformation: res.insufficientInformation ?? false,
            conflictDetected: res.conflictDetected ?? false,
            conflictExplanation: res.conflictExplanation ?? null,
          },
        ]);
        this.sending.set(false);
        if (isNew) {
          this.loadConversations();
        }
      },
      error: (err: unknown) => this.pushError(err),
    });
  }

  private pushError(err: unknown): void {
    const problem = getProblem(err);
    const message =
      problem?.status === 503
        ? `${problem.detail || 'A dependency is unavailable'}. Please try again in a moment.`
        : problemMessage(err, 'The assistant could not answer right now.');
    this.messages.update((list) => [...list, { ...this.emptyBubble('assistant', message), isError: true }]);
    this.sending.set(false);
  }

  // ---------- pending actions ----------

  confirmAction(bubble: ChatBubble): void {
    const action = bubble.pendingAction;
    if (!action || bubble.actionBusy) {
      return;
    }
    this.setActionBusy(bubble.id, true);
    this.api.confirmAction(action.id).subscribe({
      next: (res) => {
        this.patchAction(bubble.id, res.pendingAction);
        const detail = res.leaveRequest
          ? `\n\n- Type: **${res.leaveRequest.leaveType}**\n- Dates: ${res.leaveRequest.startDate} → ${res.leaveRequest.endDate} (${res.leaveRequest.daysRequested} day${res.leaveRequest.daysRequested === 1 ? '' : 's'})\n- Status: **${res.leaveRequest.status}**`
          : '';
        this.messages.update((list) => [...list, this.emptyBubble('assistant', `${res.message}${detail}`)]);
        this.toast.success('Action confirmed.');
      },
      error: () => this.setActionBusy(bubble.id, false),
    });
  }

  cancelAction(bubble: ChatBubble): void {
    const action = bubble.pendingAction;
    if (!action || bubble.actionBusy) {
      return;
    }
    this.setActionBusy(bubble.id, true);
    this.api.cancelAction(action.id).subscribe({
      next: (updated) => {
        this.patchAction(bubble.id, updated);
        this.messages.update((list) => [
          ...list,
          this.emptyBubble('system', 'Action cancelled. Nothing was submitted.'),
        ]);
      },
      error: () => this.setActionBusy(bubble.id, false),
    });
  }

  private setActionBusy(bubbleId: string, busy: boolean): void {
    this.messages.update((list) => list.map((b) => (b.id === bubbleId ? { ...b, actionBusy: busy } : b)));
  }

  private patchAction(bubbleId: string, action: PendingActionDto): void {
    this.messages.update((list) =>
      list.map((b) => (b.id === bubbleId ? { ...b, pendingAction: action, actionBusy: false } : b)),
    );
  }

  // ---------- helpers for the template ----------

  citationLabel(c: Citation): string {
    return c.pageNumber ? `${c.documentName} · p.${c.pageNumber}` : c.documentName;
  }

  securityLabel(flag: SecurityFlag): string {
    return SECURITY_LABELS[flag.type] ?? flag.type;
  }

  payloadText(payload: unknown): string {
    if (payload === null || payload === undefined) {
      return '';
    }
    if (typeof payload === 'string') {
      return payload;
    }
    try {
      return JSON.stringify(payload, null, 2);
    } catch {
      return String(payload);
    }
  }

  payloadEntries(payload: unknown): { key: string; value: string }[] {
    if (typeof payload !== 'object' || payload === null || Array.isArray(payload)) {
      return [];
    }
    return Object.entries(payload as Record<string, unknown>).map(([key, value]) => ({
      key: key.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/^./, (c) => c.toUpperCase()),
      value: typeof value === 'object' && value !== null ? JSON.stringify(value) : String(value ?? ''),
    }));
  }

  isExpired(action: PendingActionDto): boolean {
    return action.status === 'Pending' && new Date(action.expiresAt).getTime() < Date.now();
  }

  trackBubble(_index: number, b: ChatBubble): string {
    return b.id;
  }

  private emptyBubble(role: ChatBubble['role'], content: string): ChatBubble {
    return {
      id: nextId(role[0]),
      role,
      content,
      createdAt: new Date().toISOString(),
      citations: [],
      securityFlags: [],
      toolCalls: [],
      pendingAction: null,
      insufficientInformation: false,
      conflictDetected: false,
      conflictExplanation: null,
      isError: false,
      actionBusy: false,
    };
  }
}
