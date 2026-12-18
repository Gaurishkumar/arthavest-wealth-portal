import type { ApplicationStatus, DocumentType, ProductCategory } from '../api/types';

const rupee = new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 0 });
const date = new Intl.DateTimeFormat('en-IN', { day: 'numeric', month: 'short', year: 'numeric' });
const dateTime = new Intl.DateTimeFormat('en-IN', { day: 'numeric', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit' });

export const money = (value: number) => rupee.format(value);

/** 5000000 -> "₹50 lakh". Easier to read for large Indian amounts. */
export function shortMoney(value: number): string {
  const trim = (n: number) => String(Math.round(n * 100) / 100);
  if (value >= 10_000_000) return `₹${trim(value / 10_000_000)} crore`;
  if (value >= 100_000) return `₹${trim(value / 100_000)} lakh`;
  return money(value);
}

export const formatDate = (iso: string) => date.format(new Date(iso));
export const formatDateTime = (iso: string) => dateTime.format(new Date(iso));

export function timeAgo(iso: string, now = Date.now()): string {
  const minutes = Math.floor((now - new Date(iso).getTime()) / 60_000);
  if (minutes < 1) return 'just now';
  if (minutes < 60) return `${minutes} min ago`;
  const hours = Math.floor(minutes / 60);
  if (hours < 24) return `${hours} h ago`;
  const days = Math.floor(hours / 24);
  return days < 7 ? `${days} d ago` : formatDate(iso);
}

export const fileSize = (bytes: number) =>
  bytes >= 1_048_576 ? `${(bytes / 1_048_576).toFixed(1)} MB` : `${Math.max(1, Math.round(bytes / 1024))} KB`;

/** "AwaitingCustomer" -> "Awaiting customer" */
export function humanize(value: string): string {
  const words = value.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

export const documentLabel: Record<DocumentType, string> = {
  IdentityProof: 'Identity proof',
  AddressProof: 'Address proof',
  IncomeProof: 'Income proof',
  Photograph: 'Photograph',
};

export const documentHint: Record<DocumentType, string> = {
  IdentityProof: 'PAN card, passport or driving licence',
  AddressProof: 'Utility bill, passport or rental agreement',
  IncomeProof: 'Latest salary slip or income tax return',
  Photograph: 'Recent passport-size photo',
};

export const categoryLabel: Record<ProductCategory, string> = {
  Savings: 'Savings',
  FixedDeposit: 'Fixed deposit',
  MutualFund: 'Mutual fund',
  ManagedPortfolio: 'Managed portfolio',
  Loan: 'Loan',
};

export const statusLabel: Record<ApplicationStatus, string> = {
  Draft: 'Draft',
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  InfoRequired: 'Action needed',
  Approved: 'Approved',
  Rejected: 'Not approved',
  Withdrawn: 'Withdrawn',
};

export function tenureText(months: number | null): string {
  if (months === null) return 'No fixed term';
  if (months % 12 === 0) return months === 12 ? '1 year' : `${months / 12} years`;
  return `${months} months`;
}
