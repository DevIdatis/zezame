import { OrganizationRole } from './enum/organization-role.enum';

export interface LoginRequest {
  email: string;
  password: string;
}
export interface RegisterRequest {
  email: string;
  password: string;
  fullName: string;
  organizationName: string;
}
export interface TokenResponse {
  token: string;
  expires: string;
  refreshToken?: string;
}
export interface User {
  id: string;
  email: string;
  fullName: string;
  organizationId?: string;
  organizationName?: string;
  role: OrganizationRole;
}

export interface UserOrgDto {
  id: string;
  email: string;
  fullName: string;
  organizationId?: string;
  organizationName?: string;
  role: OrganizationRole;
  avatar?: string;
}

export type AssignableRole = 'Employee' | 'Manager' | 'Admin';
export type MemberRole = AssignableRole | 'Owner';
export type InvitationStatus = 'Pending' | 'Accepted' | 'Revoked' | 'Expired';

export interface Invitation {
  id: string;
  email: string;
  role: AssignableRole;
  status: InvitationStatus; // Expired lo calcula el backend a partir de la fecha
  expiresAt: string;
  createdAt: string;
  invitedByName: string | null;
  acceptedAt: string | null;
  revokedAt: string | null;
  lastSentAt: string | null;
}

/** Crear/reenviar: la invitación se guarda aunque el email no se haya podido enviar. */
export interface InvitationSendResult {
  invitation: Invitation;
  emailSent: boolean;
}

/** Lo que ve la persona invitada antes de aceptar. */
export interface InvitationPreview {
  organizationName: string;
  email: string;
  role: AssignableRole;
  status: InvitationStatus;
  expiresAt: string;
}

export interface Member {
  id: string;
  email: string;
  fullName: string;
  role: MemberRole;
  isActive: boolean;
  emailConfirmed: boolean;
  createdAt: string;
  isCurrentUser: boolean;
}

/** Uso de plazas. limit/available null = ilimitadas. */
export interface SeatUsage {
  limit: number | null;
  activeUsers: number;
  pendingInvitations: number;
  available: number | null;
  /** Más usuarios activos que plazas (tras bajar de plan): no se puede invitar ni reactivar. */
  overLimit: boolean;
  planCode: string;
  planName: string;
}

export type PlanCode = 'free' | 'starter' | 'business';
export type BillingPeriod = 'Monthly' | 'Yearly';
export type SubscriptionStatus = 'Trialing' | 'Active' | 'PastDue' | 'Canceled' | 'Incomplete';

export interface Plan {
  code: PlanCode;
  name: string;
  description: string;
  isPerSeat: boolean;
  /** Plazas del plan o máximo contratable si es por plaza; null = ilimitadas. */
  maxSeats: number | null;
  monthlyPrice: number;
  /** null = sin facturación anual. */
  yearlyPrice: number | null;
  currency: string;
  isFree: boolean;
}

export interface Subscription {
  /** Plan contratado. */
  plan: Plan;
  /** Plan que se aplica ahora (el gratuito si la suscripción no está en vigor). */
  effectivePlan: Plan;
  status: SubscriptionStatus;
  billingPeriod: BillingPeriod;
  seats: number | null;
  currentPeriodStart: string;
  currentPeriodEnd: string | null;
  trialEndsAt: string | null;
  cancelAtPeriodEnd: boolean;
  usage: SeatUsage;
  canManageBilling: boolean;
  /** Pagos configurados en este entorno. */
  paymentsEnabled: boolean;
}

/** Formato de error de la API: { statusCode, message, traceId, errors? }. */
export interface ApiError {
  statusCode: number;
  message: string;
  traceId?: string;
  errors?: Record<string, string[]>;
}

export interface CreateInvitationRequest {
  email: string;
  role: AssignableRole;
}

export interface TimeEntry {
  id: string;
  userId: string;
  startTime: string; // ISO string desde .NET
  endTime: string | null;
  durationMin: number | null;
  description: string | null;
  type: number;
}

export enum EntryType {
  Work = 0,
  Break = 1,
}

// Coincide con ProjectDto del backend
export interface Project {
  id: string;
  name: string;
  description: string | null;
  color: string;
  emoji: string | null;
  status: string; // 'Active' | 'Paused' | 'Completed'
  deadline: string | null;
  hours: number;
  progress: number;
  memberCount: number;
  tasksCompleted: number;
  tasksTotal: number;
  ownerId: string;
  ownerName: string;
  createdAt: string;
}

export interface CreateProjectRequest {
  name: string;
  description?: string | null;
  color?: string | null;
  emoji?: string | null;
  deadline?: string | null;
}

export interface UpdateProjectRequest {
  name?: string | null;
  description?: string | null;
  color?: string | null;
  emoji?: string | null;
  deadline?: string | null;
  status?: string | null;
}

// Coincide con ActivityDto del backend
export interface Activity {
  id: string;
  name: string;
  description: string | null;
  emoji: string | null;
  status: string;
  projectId: string;
  projectName: string;
  assignedToName: string | null;
  estimatedMinutes: number | null;
  actualMinutes: number | null;
  createdAt: string;
}

export interface CreateActivityRequest {
  name: string;
  description?: string | null;
  projectId: string;
  emoji?: string | null;
  assignedToId?: string | null;
  estimatedMinutes?: number | null;
}

// Reporting
export interface CalendarDay {
  day: number;
  hours: number;
  events: number;
}

export interface DayEntry {
  id: string;
  description: string | null;
  projectName: string | null;
  activityName: string | null;
  startTime: string;
  endTime: string | null;
  durationMin: number | null;
  type: string; // 'Work' | 'Break'
}

export interface DaySummary {
  date: string;
  totalMinutes: number;
  taskCount: number;
  entries: DayEntry[];
}

export interface ReportSummary {
  totalHours: number;
  totalChange: number;
  avgDailyHours: number;
  avgChange: number;
  productivity: number;
  productivityChange: number;
  focusHours: number;
  focusChange: number;
}

export interface ProjectBreakdown {
  name: string;
  hours: number;
  percentage: number;
}

export interface WeeklyPoint {
  week: string;
  hours: number;
  target: number;
}

export interface TeamMember {
  name: string;
  avatar: string;
  hours: number;
  productivity: number;
}

// Perfil (GET/PUT /api/users/me)
export interface Profile {
  id: string;
  email: string;
  fullName: string;
  role: string;
  timezone: string | null;
  language: string | null;
}

export interface UpdateProfileRequest {
  fullName?: string;
  email?: string;
  timezone?: string;
  language?: string;
}

export interface ChangePasswordRequest {
  currentPassword: string;
  newPassword: string;
}

// Se llama AppNotification para no chocar con el tipo global 'Notification' del navegador.
export interface AppNotification {
  id: string;
  title: string;
  message: string;
  type: string; // 'Info' | 'Welcome' | 'Activity' | 'Project'
  isRead: boolean;
  createdAt: string;
}
