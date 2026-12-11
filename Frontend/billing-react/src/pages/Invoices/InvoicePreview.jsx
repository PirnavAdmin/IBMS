import ArrowBack from '@mui/icons-material/ArrowBack';
import { useEffect, useMemo, useState } from "react";
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import { Link, useParams } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { templateApi } from "billing-api-client";
import { invoiceService, invoiceError } from "./services/invoiceService";
import { InvoiceDocument } from "./components/InvoiceDocument";
import { LiveGalleryDocumentPreview } from "../InvoiceTemplates/LiveGalleryDocumentPreview";
import {
  configFromTemplate,
  isCustomizableGalleryConfig,
} from "../InvoiceTemplates/templateCustomizationHelpers";
import "../InvoiceTemplates/invoice-templates.css";
import {
  InvoiceShell,
  InvoiceState,
  useInvoiceUser,
} from "./components/InvoiceShared";
export function InvoicePreview() {
  const { id } = useParams();
  const user = useInvoiceUser();
  const [url, setUrl] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const invoice = useQuery({
    queryKey: ["invoice", id],
    queryFn: () => invoiceService.get(id),
    enabled: user.permissions.view,
    retry: false,
    staleTime: 0,
  });
  const templateSelections = useQuery({
    queryKey: ["template-selections"],
    queryFn: () => templateApi.getSelections(),
    enabled: user.permissions.view,
    staleTime: 0,
    refetchOnMount: "always",
    retry: false,
  });
  const selectedInvoiceTemplateConfig = useMemo(() => {
    const sel = templateSelections.data;
    if (!sel || sel.invoiceUseProtectedDefault || !sel.invoiceSelectedTemplate) {
      return null;
    }
    const cfg = configFromTemplate(sel.invoiceSelectedTemplate, true);
    return isCustomizableGalleryConfig(cfg) || !cfg.usePirnavStandardLayout ? cfg : null;
  }, [templateSelections.data]);
  useEffect(
    () => () => {
      if (url) URL.revokeObjectURL(url);
    },
    [url],
  );
  async function openPdf() {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      await templateApi.generateInvoicePdf(invoice.data.id, {
        invoiceId: invoice.data.id,
        overrideTemplateId: null,
        forceRegenerate: false,
      });
      const blob = await templateApi.downloadInvoicePdf(invoice.data.id, true);
      if (!blob?.size || !blob.type.includes("pdf"))
        throw new Error("The server did not return an invoice PDF.");
      setUrl(URL.createObjectURL(blob));
    } catch (e) {
      setError(invoiceError(e));
    } finally {
      setBusy(false);
    }
  }
  return (
    <InvoiceShell
      title="Invoice Preview"
      subtitle="Review the saved invoice. Open the server PDF for the final branding and document snapshot."
      actions={
        <>
          <Button component={Link} to={`/invoices/${id}`} variant="outlined" className="workspace-back-button invoice-preview-action" startIcon={<ArrowBack />}>
            Back to invoice
          </Button>
          {invoice.data?.status === "Draft" && (
            <Button className="invoice-preview-action" variant="outlined" component={Link} to={`/invoices/${id}/edit`}>
              Edit draft
            </Button>
          )}
          {invoice.data && invoice.data.status !== "Draft" && (
            <Button variant="contained" disabled={busy} onClick={openPdf}>
              Open server PDF
            </Button>
          )}
        </>
      }
    >
      <InvoiceState
        loading={invoice.isFetching}
        error={invoice.error}
        retry={() => invoice.refetch()}
      />
      {error && <Alert severity="error">{error}</Alert>}
      {!user.isPending && !user.permissions.view && (
        <Alert severity="warning">
          You do not have permission to view invoices.
        </Alert>
      )}
      {url ? (
        <iframe className="invoice-pdf" title="Server invoice PDF" src={url} />
      ) : (
        invoice.data && (
          selectedInvoiceTemplateConfig ? (
            <>
              <Alert severity="info">
                Showing selected template preview ({selectedInvoiceTemplateConfig.name || 'Custom Template'}).
                {invoice.data.status !== "Draft" ? " Click Open server PDF for the finalized official PDF document." : ""}
              </Alert>
              <LiveGalleryDocumentPreview
                config={selectedInvoiceTemplateConfig}
                documentType="Invoice"
                actualDocument={invoice.data}
              />
            </>
          ) : (
            <>
              <Alert severity="info">
                Printable overview uses persisted line amounts and current
                customer contact details. The server PDF supplies the
                authoritative branding and snapshot.
              </Alert>
              <InvoiceDocument invoice={invoice.data} />
            </>
          )
        )
      )}
    </InvoiceShell>
  );
}
