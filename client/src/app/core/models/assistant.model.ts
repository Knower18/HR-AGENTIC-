import { PendingActionStatus } from './enums';
import { LeaveRequestDto } from './leave.model';

export interface Citation {
  sourceIndex: number;
  documentId: string;
  documentName: string;
  pageNumber: number | null;
  snippet: string;
  score: number;
}

export type SecurityFlagType =
  | 'PromptInjectionSuspected'
  | 'UnauthorizedDocumentRequest'
  | 'CrossUserAccessAttempt';

export interface SecurityFlag {
  type: SecurityFlagType;
  detail: string;
}

export interface AskRequest {
  question: string;
}

export interface AskResponse {
  answer: string;
  citations: Citation[];
  insufficientInformation: boolean;
  conflictDetected: boolean;
  conflictExplanation: string | null;
  securityFlags: SecurityFlag[];
}

export interface ChatRequest {
  message: string;
  conversationId?: string | null;
}

export interface ToolCallInfo {
  name: string;
  arguments: string;
  result: string;
  succeeded: boolean;
}

export interface PendingActionDto {
  id: string;
  actionType: 'CreateLeaveRequest';
  summary: string;
  payload: unknown;
  status: PendingActionStatus;
  expiresAt: string;
}

export interface ChatResponse {
  conversationId: string;
  messageId: string;
  reply: string;
  citations: Citation[];
  pendingAction: PendingActionDto | null;
  toolCalls: ToolCallInfo[];
  securityFlags: SecurityFlag[];
  /** Optional extensions: rendered if the backend includes them on the agent reply. */
  insufficientInformation?: boolean;
  conflictDetected?: boolean;
  conflictExplanation?: string | null;
}

export interface ConversationDto {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string;
}

export interface ChatMessageDto {
  id: string;
  role: 'user' | 'assistant';
  content: string;
  citations: Citation[];
  createdAt: string;
}

export interface ConversationDetail {
  conversation: ConversationDto;
  messages: ChatMessageDto[];
}

export interface ConfirmActionResponse {
  pendingAction: PendingActionDto;
  leaveRequest: LeaveRequestDto | null;
  message: string;
}
