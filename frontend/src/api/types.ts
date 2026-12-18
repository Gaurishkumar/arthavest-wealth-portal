// Mirrors the C# DTOs. Enums arrive as strings.

export type Role = 'Customer' | 'KycOfficer' | 'SupportAgent' | 'Admin';
export interface SignedInUser { id: string; fullName: string; email: string; role: Role }
export interface AuthResponse { accessToken: string; expiresAt: string; user: SignedInUser }
export interface Paged<T> { items: T[]; page: number; pageSize: number; totalCount: number }

export type EmploymentType = 'Salaried' | 'SelfEmployed' | 'BusinessOwner' | 'Student' | 'Retired' | 'Unemployed';
export type RiskAppetite = 'Conservative' | 'Moderate' | 'Aggressive';
export interface Profile {
  fullName: string; dateOfBirth: string; phoneNumber: string; maskedTaxId: string;
  addressLine: string; city: string; state: string; postalCode: string;
  employmentType: EmploymentType; annualIncome: number; riskAppetite: RiskAppetite; updatedAt: string;
}

export type ProductCategory = 'Savings' | 'FixedDeposit' | 'MutualFund' | 'ManagedPortfolio' | 'Loan';
export type DocumentType = 'IdentityProof' | 'AddressProof' | 'IncomeProof' | 'Photograph';
export type DocumentStatus = 'Pending' | 'Verified' | 'Rejected';
export interface Product {
  id: string; code: string; name: string; category: ProductCategory; tagline: string; description: string;
  indicativeRate: number; rateLabel: string; minAmount: number; maxAmount: number;
  minAge: number; maxAge: number; minAnnualIncome: number;
  minTenureMonths: number | null; maxTenureMonths: number | null;
  isActive: boolean; requiredDocuments: DocumentType[]; isEligible: boolean | null; eligibilityProblems: string[];
}

export interface KycDocument {
  id: string; type: DocumentType; status: DocumentStatus; fileName: string; contentType: string;
  sizeBytes: number; uploadedAt: string; reviewedAt: string | null; rejectionReason: string | null;
}

export type ApplicationStatus =
  'Draft' | 'Submitted' | 'UnderReview' | 'InfoRequired' | 'Approved' | 'Rejected' | 'Withdrawn';
export interface ApplicationListItem {
  id: string; referenceNumber: string; productName: string; category: ProductCategory; amount: number;
  tenureMonths: number | null; status: ApplicationStatus; createdAt: string; updatedAt: string; submittedAt: string | null;
}
export interface TimelineEntry {
  from: ApplicationStatus | null; to: ApplicationStatus; changedBy: string; note: string | null; at: string;
}
export interface ApplicationDetail {
  id: string; referenceNumber: string; productId: string; productName: string; category: ProductCategory;
  minAmount: number; maxAmount: number; minTenureMonths: number | null; maxTenureMonths: number | null;
  amount: number; tenureMonths: number | null; purpose: string | null; status: ApplicationStatus;
  decisionReason: string | null; createdAt: string; submittedAt: string | null; decidedAt: string | null;
  rowVersion: string; requiredDocuments: { type: DocumentType; document: KycDocument | null }[]; timeline: TimelineEntry[];
}
export interface ReviewListItem {
  id: string; referenceNumber: string; customerName: string; productName: string; category: ProductCategory;
  amount: number; status: ApplicationStatus; assignedOfficerId: string | null; assignedOfficerName: string | null;
  submittedAt: string | null;
}
export interface ReviewDetail {
  application: ApplicationDetail; customer: Profile; customerEmail: string;
  assignedOfficerId: string | null; assignedOfficerName: string | null; eligibilityProblems: string[];
}
export interface ReviewSummary { submitted: number; myReviews: number; awaitingCustomer: number; decidedLast7Days: number }

export type TicketCategory = 'Account' | 'Application' | 'KycDocuments' | 'Payments' | 'Technical' | 'Complaint' | 'Other';
export type TicketStatus = 'Open' | 'InProgress' | 'AwaitingCustomer' | 'Resolved' | 'Closed';
export type TicketPriority = 'Low' | 'Normal' | 'High' | 'Urgent';
export type Sentiment = 'Positive' | 'Neutral' | 'Negative' | 'VeryNegative';
export type ReplyTone = 'Professional' | 'Empathetic' | 'Concise';
export interface TicketMessage {
  id: string; author: 'Customer' | 'Agent'; authorName: string; body: string; isInternal: boolean; sentAt: string;
}
export interface TicketListItem {
  id: string; referenceNumber: string; subject: string; category: TicketCategory; status: TicketStatus;
  createdAt: string; updatedAt: string;
}
export interface TicketDetail extends Omit<TicketListItem, 'updatedAt'> {
  applicationId: string | null; applicationReference: string | null; messages: TicketMessage[];
}
export interface AgentTicketListItem extends TicketListItem {
  priority: TicketPriority; sentiment: Sentiment | null; customerId: string; customerName: string | null;
  assignedAgentId: string | null; assignedAgentName: string | null;
}
export interface NextBestAction { type: string; title: string; reason: string }
export interface TicketAnalysis {
  id: string; summary: string; keyPoints: string[]; sentiment: Sentiment; sentimentScore: number;
  sentimentReason: string; suggestedResponse: string; nextActions: NextBestAction[]; tone: ReplyTone;
  provider: string; isFallback: boolean; latencyMs: number; outcome: string; createdAt: string;
  /** Time of the newest customer message that was analysed. */
  analyzedThrough: string;
}
export interface AgentTicketDetail extends TicketListItem {
  priority: TicketPriority; customerId: string; customerName: string; customerEmail: string;
  assignedAgentId: string | null; assignedAgentName: string | null;
  application: { referenceNumber: string; productName: string; status: ApplicationStatus; submittedAt: string | null } | null;
  messages: TicketMessage[]; latestAnalysis: TicketAnalysis | null;
}
export interface SupportSummary { open: number; mine: number; awaitingCustomer: number; unhappy: number }

export interface AppNotification {
  id: string; type: string; title: string; body: string; link: string | null; createdAt: string; isRead: boolean;
}

export interface NamedCount { name: string; count: number }
export interface AdminDashboard {
  customers: number; openApplications: number; pendingDocuments: number; activeTickets: number;
  applicationsByStatus: NamedCount[]; ticketsBySentiment: NamedCount[]; suggestionOutcomes: NamedCount[];
  fallbackAnalyses: number; totalAnalyses: number; pendingOutbox: number; failedOutbox: number;
}
export interface UserListItem { id: string; fullName: string; email: string; role: Role; isActive: boolean; createdAt: string }
export interface AuditItem {
  id: number; actor: string; action: string; entityType: string; entityId: string; details: string | null;
  ipAddress: string | null; correlationId: string | null; occurredAt: string;
}
