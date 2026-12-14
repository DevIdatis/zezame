import { OrganizationRole } from './enum/organization-role.enum';

export interface LoginRequest {
  email: string;
  password: string;
  /** BL-37: organización elegida cuando el email tiene cuenta en varias. */
  organizationId?: string;
}

/** BL-37: organización en la que el email tiene cuenta (rol: Owner, Admin, Manager o Employee). */
export interface OrganizationChoice {
  organizationId: string;
  organizationName: string;
  role: string;
}

/** BL-37: la contraseña es correcta, pero hay que elegir organización para entrar. */
export interface OrganizationChoiceRequired {
  organizationRequired: true;
  organizations: OrganizationChoice[];
}

export function isOrganizationChoice(value: unknown): value is OrganizationChoiceRequired {
  return !!value && typeof value === 'object' && (value as OrganizationChoiceRequired).organizationRequired === true;
}

/** BL-37: organizaciones enlazadas de la sesión actual (selector del panel). */
export interface LinkedOrganization extends OrganizationChoice {
  current: boolean;
  twoFactor: boolean;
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
  /** Ya no llega en el cuerpo: la API lo pone en una cookie HttpOnly. */
  refreshToken?: string | null;
  /** Usuario de la sesión (la API lo envía siempre; opcional para respuestas antiguas). */
  user?: { avatarKey?: string | null } | null;
}
/** BL-32: el login pide el código de la app de autenticación. */
export interface TwoFactorChallenge {
  twoFactorRequired: true;
  challenge: string;
}

export function isTwoFactorChallenge(value: unknown): value is TwoFactorChallenge {
  return !!value && typeof value === 'object' && (value as TwoFactorChallenge).twoFactorRequired === true;
}

export interface TwoFactorStatus {
  enabled: boolean;
  enabledAt: string | null;
  recoveryCodesLeft: number;
}

export interface TwoFactorSetup {
  /** Clave en grupos de 4 para teclearla en la app. */
  manualKey: string;
  /** otpauth:// — en el móvil abre la app de autenticación. */
  otpAuthUri: string;
}

export interface User {
  id: string;
  email: string;
  fullName: string;
  organizationId?: string;
  organizationName?: string;
  role: OrganizationRole;
  /** Administrador de plataforma (sin organización). Solo para la interfaz: la API lo comprueba en BD. */
  isPlatformAdmin?: boolean;
  /** BL-34: clave de la foto de perfil; null = iniciales. */
  avatarKey?: string | null;
}

export interface UserOrgDto {
  id: string;
  email: string;
  fullName: string;
  organizationId?: string;
  organizationName?: string;
  role: OrganizationRole;
  /** BL-34: clave de la foto de perfil; null = iniciales. */
  avatarKey?: string | null;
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
  /** BL-37: el email ya tiene cuenta en otra organización (se acepta con la contraseña actual). */
  hasAccount?: boolean;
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
  /** BL-32: verificación en dos pasos activada. */
  twoFactorEnabled?: boolean;
  /** BL-34: clave de la foto de perfil; null = iniciales. */
  avatarKey?: string | null;
}

/** Resultado de una baja (RGPD): anonimizada ya o nombre conservado hasta retainUntil. */
export interface AccountRemoval {
  anonymized: boolean;
  retainUntil: string | null;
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
  projectId?: string | null;
  activityId?: string | null;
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
  /** Si quien lo ve puede editarlo, gestionar miembros y borrarlo (lo decide la API). */
  canManage: boolean;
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
  /** true para quitar la fecha de finalización (deadline null significa «no cambiar»). */
  clearDeadline?: boolean;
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
  assignedToId: string | null;
}

export type ActivityStatus = 'Todo' | 'InProgress' | 'Done' | 'Cancelled';

export const ACTIVITY_STATUS_LABELS: Record<ActivityStatus, string> = {
  Todo: 'Pendiente',
  InProgress: 'En curso',
  Done: 'Hecha',
  Cancelled: 'Cancelada',
};

export interface UpdateActivityRequest {
  name: string;
  description?: string | null;
  emoji?: string | null;
  assignedToId?: string | null;
  estimatedMinutes?: number | null;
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
  projectId?: string | null;
  activityId?: string | null;
}

/** Cambio registrado en el historial de un registro de tiempo. */
export interface EntryAudit {
  id: string;
  action: 'created_manual' | 'updated' | 'deleted';
  actorUserId: string;
  actorName: string;
  reason: string | null;
  before: string | null;
  after: string | null;
  createdAt: string;
  /** BL-30: quién aprobó la corrección (null si se aplicó sin aprobación). */
  approvedByName?: string | null;
}

/** BL-30: corrección de un registro pendiente de aprobación (o ya decidida). */
export interface CorrectionRequest {
  id: string;
  userId: string;
  userName: string;
  kind: 'create' | 'update' | 'delete';
  timeEntryId: string | null;
  startTime: string | null;
  endTime: string | null;
  description: string | null;
  projectId: string | null;
  activityId: string | null;
  /** Instantánea JSON del registro al pedirla (corregir o borrar). */
  before: string | null;
  reason: string | null;
  status: 'pending' | 'approved' | 'rejected' | 'cancelled';
  createdAt: string;
  reviewedByName: string | null;
  reviewedAt: string | null;
  reviewComment: string | null;
}

/** Respuesta 202 cuando la organización exige aprobar las correcciones. */
export interface PendingCorrection {
  pending: true;
  request: CorrectionRequest;
}

export function isPendingCorrection(value: unknown): value is PendingCorrection {
  return !!value && typeof value === 'object' && (value as PendingCorrection).pending === true;
}

export interface DaySummary {
  date: string;
  totalMinutes: number;
  taskCount: number;
  entries: DayEntry[];
}

// Resumen del mes. totalHours = solo trabajo; las pausas van aparte (breakHours).
export interface ReportSummary {
  totalHours: number;
  totalChange: number;
  avgDailyHours: number;
  avgChange: number;
  breakHours: number;
  breakChange: number;
  daysWorked: number;
  daysChange: number;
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
  avatarKey?: string | null;
  hours: number;
  breakHours: number;
}

// Perfil (GET/PUT /api/users/me)
export interface Profile {
  id: string;
  email: string;
  fullName: string;
  role: string;
  timezone: string | null;
  language: string | null;
  avatarKey?: string | null;
}

/** BL-35: avisos que llegan también por email (seguridad, siempre). */
export interface NotificationPreferences {
  timer: boolean;
  corrections: boolean;
  tasks: boolean;
  team: boolean;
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
  /** De qué trata, para filtrar en la página de notificaciones. */
  category?: NotificationCategory;
  /** Ruta de la aplicación a la que lleva (p. ej. /dashboard/calendar), si la hay. */
  link?: string | null;
}

export type NotificationCategory = 'General' | 'Timer' | 'Corrections' | 'Tasks' | 'Team' | 'Security';

export interface NotificationPage {
  items: AppNotification[];
  total: number;
  page: number;
  pageSize: number;
  unread: number;
}

export type NotificationBulkAction = 'read' | 'unread' | 'delete';

// ===== Administración de plataforma (Fase 9) =====

export interface Paged<T> {
  items: T[];
  total: number;
  page: number;
  pageSize: number;
}

export interface PlanCount {
  code: PlanCode;
  name: string;
  organizations: number;
  seats: number;
}

export interface PlatformStats {
  organizations: number;
  activeOrganizations: number;
  suspendedOrganizations: number;
  users: number;
  activeUsers: number;
  byPlan: PlanCount[];
  /** Ingresos mensuales cobrados por Stripe, sin IVA. No incluye asignaciones manuales. */
  billedMonthlyRevenue: number;
  billedSubscriptions: number;
  manualSubscriptions: number;
  currency: string;
}

export interface PlatformOrganization {
  id: string;
  name: string;
  isActive: boolean;
  createdAt: string;
  ownerName: string | null;
  ownerEmail: string | null;
  planCode: PlanCode;
  planName: string;
  status: SubscriptionStatus;
  seats: number | null;
  /** Pagada a través de Stripe. */
  billed: boolean;
  activeUsers: number;
}

export interface PlatformMember {
  id: string;
  fullName: string;
  email: string;
  role: MemberRole;
  isActive: boolean;
  emailConfirmed: boolean;
  createdAt: string;
}

export interface OrganizationActivity {
  projects: number;
  timeEntriesLast30Days: number;
  lastTimeEntryAt: string | null;
  pendingInvitations: number;
}

export interface AuditEntry {
  id: string;
  createdAt: string;
  actorEmail: string;
  action: string;
  organizationId: string | null;
  organizationName: string | null;
  summary: string | null;
  reason: string | null;
}

export interface PlatformOrganizationDetail {
  organization: PlatformOrganization;
  subscription: Subscription;
  members: PlatformMember[];
  activity: OrganizationActivity;
  recentAudit: AuditEntry[];
}

export type OrganizationStatusFilter = 'all' | 'active' | 'suspended';

// ===== Informe por persona y rango (GET /api/reports/range). Duraciones en minutos. =====
/** BL-29: estado de una persona del equipo, derivado de su temporizador. */
export interface TeamStatus {
  userId: string;
  fullName: string;
  role: string;
  state: 'working' | 'paused' | 'idle';
  since: string | null;
  projectName: string | null;
  activityName: string | null;
  description: string | null;
  lastActivityAt: string | null;
}

export interface ReportPerson {
  id: string;
  fullName: string;
  email: string;
  role: string;
  isActive: boolean;
  /** Dada de baja: su registro se conserva; el nombre ya lleva «(baja)» o está anonimizado. */
  removed?: boolean;
}

export interface RangeDay {
  date: string; // YYYY-MM-DD (día local)
  workMinutes: number;
  breakMinutes: number;
  firstStart: string | null;
  lastEnd: string | null;
  /** Jornada prevista ese día (minutos). */
  targetMinutes: number;
}

export interface RangeProject {
  name: string;
  minutes: number;
  percentage: number;
}

export interface RangeEntry {
  id: string;
  date: string;
  startTime: string;
  endTime: string | null;
  minutes: number;
  type: 'Work' | 'Break';
  projectId: string | null;
  projectName: string | null;
  activityId: string | null;
  activityName: string | null;
  description: string | null;
}

export interface RangeReport {
  userId: string;
  fullName: string;
  from: string;
  to: string;
  timeZone: string;
  workMinutes: number;
  breakMinutes: number;
  daysWorked: number;
  avgDailyMinutes: number;
  days: RangeDay[];
  projects: RangeProject[];
  entries: RangeEntry[];
  /** Objetivo según la jornada, contado hasta `targetUntil` (hoy si el rango llega al futuro). */
  targetMinutes: number;
  /** Trabajado − objetivo: positivo = horas extra, negativo = déficit. */
  balanceMinutes: number;
  targetUntil: string | null;
  weeklyTargetMinutes: number;
}

/** Jornada: minutos previstos de lunes (0) a domingo (6). */
export interface WorkWeek {
  userId: string;
  days: number[];
  /** true = jornada propia; false = hereda la de la organización. */
  custom: boolean;
  organizationDays: number[];
  weeklyMinutes: number;
}

export interface OrganizationWorkWeek {
  days: number[];
  weeklyMinutes: number;
}

/** BL-38: cumpleaños (solo día y mes), compartido con la organización con consentimiento. */
export interface Birthday {
  month: number | null;
  day: number | null;
  consentAt: string | null;
}

export interface UpcomingBirthday {
  userId: string;
  fullName: string;
  avatarKey: string | null;
  month: number;
  day: number;
  daysUntil: number;
  isMe: boolean;
}
