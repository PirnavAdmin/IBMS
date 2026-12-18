import { useEffect, useState } from "react";
import Alert from '@mui/material/Alert';
import Breadcrumbs from '@mui/material/Breadcrumbs';
import Button from '@mui/material/Button';
import LinearProgress from '@mui/material/LinearProgress';
import TextField from '@mui/material/TextField';
import { DashboardErrorState } from "../../../components/dashboard/DashboardStates";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { apiClient } from "billing-api-client";
import {
  invoiceError,
  invoicePermissions,
  resolveCurrentUser,
} from "../services/invoiceService";
import "../styles/invoices.css";
export function useDebounced(value, wait = 275) {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), wait);
    return () => clearTimeout(timer);
  }, [value, wait]);
  return debounced;
}
export function useInvoiceUser() {
  const query = useQuery({
    queryKey: ["auth-user"],
    queryFn: () => apiClient.get("/api/Auth/me"),
    retry: false,
    staleTime: 60000,
  });
  const resolved = resolveCurrentUser(query.data);
  return {
    ...query,
    data: resolved || query.data,
    permissions: invoicePermissions(query.data || resolved),
  };
}
export const money = (amount, currency) =>
  amount == null || !Number.isFinite(Number(amount)) || !currency
    ? "NA"
    : (() => {
        try {
          return new Intl.NumberFormat("en-IN", {
            style: "currency",
            currency,
            minimumFractionDigits: 2,
          }).format(amount);
        } catch {
          return `${currency} ${amount}`;
        }
      })();
export { displayDate as date } from '../../../utils/localDate';

export { DateField } from '../../../components/DateField';

export const identifier = (invoice) =>
  invoice.invoiceNumber || `Draft #${invoice.id}`;
export function InvoiceShell({ title, subtitle, actions, children }) {
  return (
    <main className="invoice-page">
      {title !== "Invoices" && (
        <Breadcrumbs aria-label="Breadcrumb">
          <Link to="/invoices">Invoices</Link>
          <span>{title}</span>
        </Breadcrumbs>
      )}
      <header className="invoice-heading">
        <div>
          <span className="invoice-eyebrow">Billing workspace</span>
          <h1>{title}</h1>
          <p>{subtitle}</p>
        </div>
        <div className="invoice-actions">{actions}</div>
      </header>
      {children}
    </main>
  );
}
export function InvoiceState({ loading, error, empty, retry }) {
  return (
    <>
      {loading && !error && (
        <div className="invoice-loading" role="status">
          <LinearProgress />
          <p>Loading invoice data...</p>
        </div>
      )}
      {error && (
        <DashboardErrorState title="Unable to load invoice data" message={invoiceError(error)} onRetry={retry} />
      )}
      {!loading && !error && empty && (
        <div className="invoice-empty">{empty}</div>
      )}
    </>
  );
}
export function InvoiceStatus({ status }) {
  return (
    <span className="invoice-status" data-status={status}>
      <span className="invoice-status-dot" aria-hidden="true" />
      {status}
    </span>
  );
}
export function InvoiceValues({ values }) {
  return (
    <dl className="invoice-values">
      {values.map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{value == null || value === "" ? "NA" : value}</dd>
        </div>
      ))}
    </dl>
  );
}
export function InvoiceTotals({ invoice, calculation, currency, readOnlyStyle = false, taxBreakdown = [] }) {
  const isCalc = Boolean(calculation);
  const hasReadOnlyStyle = isCalc || readOnlyStyle;
  const activeCurrency = currency || invoice?.currency || "INR";
  const formatSummaryAmount = value => value == null || value === "" ? "NA" : money(value, activeCurrency);
  const calculatedDiscount = (Number(calculation?.totalLineDiscounts) || 0) + (Number(calculation?.invoiceDiscountAmount) || 0);
  const calculatedTaxableBase = calculation?.taxableSubtotal ?? (
    calculation?.grossSubtotal != null ? Math.max(0, Number(calculation.grossSubtotal) - calculatedDiscount) : null
  );
  const persistedTaxableBase = invoice?.taxableAmount ?? (
    invoice?.subtotal != null ? Math.max(0, Number(invoice.subtotal) - (Number(invoice.discountAmount) || 0)) : null
  );

  const resolvedTaxBreakdown = (() => {
    if (Array.isArray(taxBreakdown) && taxBreakdown.length > 0) return taxBreakdown;
    if (!isCalc && Array.isArray(invoice?.items) && invoice.items.length > 0) {
      const grouped = new Map();
      for (const item of invoice.items) {
        const taxAmt = Number(item.taxAmount || 0);
        if (taxAmt <= 0) continue;
        const rawType = String(item.taxType || "").trim();
        if (rawType.includes("+")) {
          const parts = rawType.split("+").map((p) => p.trim()).filter(Boolean);
          const parsed = parts.map((part) => {
            const m = part.match(/^([A-Za-z0-9 ]+?)\s+(\d+(?:\.\d+)?)\s*%?$/);
            return m ? { taxType: m[1].trim(), rate: Number(m[2]) } : { taxType: part, rate: null };
          });
          const ratedSum = parsed.reduce((s, p) => s + (p.rate != null ? p.rate : 0), 0);
          if (ratedSum > 0 && parsed.every((p) => p.rate != null)) {
            let remaining = taxAmt;
            parsed.forEach((p, idx) => {
              const share = idx === parsed.length - 1
                ? remaining
                : Math.round(((taxAmt * p.rate) / ratedSum) * 100) / 100;
              remaining = Math.round((remaining - share) * 100) / 100;
              const label = `${p.taxType} (${p.rate}%)`;
              grouped.set(label, (grouped.get(label) || 0) + share);
            });
          } else {
            const perPart = taxAmt / parts.length;
            for (const part of parts) {
              grouped.set(part, (grouped.get(part) || 0) + perPart);
            }
          }
        } else if (rawType && rawType.toUpperCase() !== "GST") {
          const rateNum = Number(item.taxRate || 0);
          const label = rateNum > 0 ? `${rawType} (${rateNum}%)` : rawType;
          grouped.set(label, (grouped.get(label) || 0) + taxAmt);
        }
      }
      if (grouped.size > 0) {
        return [...grouped.entries()].map(([label, amount]) => ({ label, amount }));
      }
    }
    return [];
  })();

  const taxSummaryRows = resolvedTaxBreakdown.length > 0
    ? resolvedTaxBreakdown.map((entry) => [entry.label, entry.amount])
    : [["Tax", isCalc ? calculation.totalTaxes : invoice?.taxAmount]];

  const baseRows = isCalc
    ? [
        ["Subtotal", calculation.grossSubtotal],
        ["Discount", calculatedDiscount],
        ["Taxable Base", calculatedTaxableBase],
        ...taxSummaryRows,
        ["Additional Charges", (Number(calculation.chargesTotal) || 0) + (Number(calculation.taxOnChargesTotal) || 0)],
        ["Rounding", calculation.roundingAdjustment || 0],
      ]
    : [
        ["Subtotal", invoice?.subtotal],
        ["Discount", invoice?.discountAmount],
        ["Taxable Base", persistedTaxableBase],
        ...taxSummaryRows,
        ["Additional Charges", invoice?.chargesAmount],
        ["Rounding", invoice?.roundingAmount || 0],
      ];

  const grandTotal = isCalc ? calculation.grandTotal : invoice?.totalAmount;

  return (
    <section className={`invoice-total-panel${hasReadOnlyStyle ? " invoice-total-panel-calculated" : ""}`}>
      <div className="invoice-total-header">
        <h2>Financial Summary</h2>
        <span className="invoice-preview-tag">
          {isCalc ? "Authoritative Preview" : "Persisted totals"}
        </span>
      </div>
      {isCalc && <p className="invoice-calculated-note">Calculated automatically from line items, taxes and adjustments.</p>}
      <dl className="invoice-summary-list">
        {baseRows.map(([label, value]) => (
          <div key={label} className={`invoice-summary-row${hasReadOnlyStyle && label !== "Discount" ? " invoice-calculated-row" : ""}`}>
            <dt>{label}</dt>
            <dd>{formatSummaryAmount(value)}</dd>
          </div>
        ))}
      </dl>

      <div className="invoice-grand-total-row">
        <span>Grand Total</span>
        <strong>{formatSummaryAmount(grandTotal)}</strong>
      </div>

      {!isCalc && invoice && (invoice.paidAmount != null || invoice.balanceAmount != null) && (
        <div className="invoice-post-issue-balances">
          <div className="invoice-summary-row">
            <span>Paid</span>
            <strong>{money(invoice.paidAmount || 0, activeCurrency)}</strong>
          </div>
          <div className="invoice-summary-row">
            <span>Credits</span>
            <strong>{money(invoice.creditedAmount || 0, activeCurrency)}</strong>
          </div>
          <div className="invoice-summary-row invoice-balance-row">
            <span>Outstanding</span>
            <strong>{money(invoice.balanceAmount || 0, activeCurrency)}</strong>
          </div>
        </div>
      )}

      {calculation?.appliedTaxes?.length > 0 && (
        <div className="invoice-tax-breakdown">
          <span className="invoice-tax-breakdown-title">Tax Breakdown</span>
          {calculation.appliedTaxes.map((tax, index) => (
            <div key={index} className="invoice-tax-breakdown-row">
              <span>{tax.taxName} ({tax.rate}%)</span>
              <strong>{money(tax.taxAmount, activeCurrency)}</strong>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}
