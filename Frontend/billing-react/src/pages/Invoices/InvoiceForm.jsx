import { useEffect, useMemo, useRef, useState } from "react";
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';
import Alert from '@mui/material/Alert';
import Autocomplete from '@mui/material/Autocomplete';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import IconButton from '@mui/material/IconButton';
import InputAdornment from '@mui/material/InputAdornment';
import MenuItem from '@mui/material/MenuItem';
import Radio from '@mui/material/Radio';
import RadioGroup from '@mui/material/RadioGroup';
import Switch from '@mui/material/Switch';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Add from '@mui/icons-material/Add';
import ArrowBack from '@mui/icons-material/ArrowBack';
import ArrowDownward from '@mui/icons-material/ArrowDownward';
import ArrowUpward from '@mui/icons-material/ArrowUpward';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import PersonOutline from '@mui/icons-material/PersonOutline';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import Tag from '@mui/icons-material/Tag';
import LocalOfferOutlined from '@mui/icons-material/LocalOfferOutlined';
import { FeedbackSnackbar } from '../../components/FeedbackSnackbar';
import { Link, useNavigate, useParams } from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import {
  invoiceService,
  invoiceError,
  financialBlockers,
  invalidateInvoices,
  createSubmissionGuard,
} from "./services/invoiceService";
import {
  blankInvoice,
  blankItem,
  formFromInvoice,
  validateInvoice,
  invoiceDto,
  calculationDto,
  productToItem,
  getTodayIso,
  getOneMonthLaterIso,
} from "./validation/invoiceValidation";
import {
  InvoiceShell,
  InvoiceState,
  InvoiceTotals,
  InvoiceValues,
  DateField,
  useDebounced,
  useInvoiceUser,
  identifier,
  money,
} from "./components/InvoiceShared";
import { numberingService } from "../NumberingSettings/services/numberingService";
import { useRegionalSettings } from "../../services/regionalSettingsService";
import { getBillingCurrencyPreference } from "../../utils/billingCurrencyPreference";
function ProductSelect({ item, onSelect, error, disabled }) {
  const [search, setSearch] = useState("");
  const term = useDebounced(search);
  const products = useQuery({
    queryKey: ["invoices", "products", term],
    queryFn: () => invoiceService.products(term),
    enabled: !disabled,
    retry: false,
  });
  const selected = item.productId
    ? { id: Number(item.productId), name: item.productName || item.description }
    : null;
  const options = products.data?.items || [];
  return (
    <div>
      <Autocomplete
        options={options}
        filterOptions={(values) => values}
        value={selected}
        disabled={disabled}
        loading={products.isFetching}
        getOptionLabel={(option) => option.name || ""}
        isOptionEqualToValue={(a, b) => a.id === b.id}
        onInputChange={(_, value, reason) => {
          if (reason === "input") setSearch(value);
        }}
        onChange={(_, value) => onSelect(value)}
        renderInput={(params) => (
          <TextField
            {...params}
            size="small"
            required
            placeholder="Choose product or service"
            inputProps={{ ...params.inputProps, "aria-label": "Product / Service" }}
            error={Boolean(error)}
            helperText={error}
          />
        )}
      />
      {products.error && (
        <Alert
          severity="error"
          action={<Button onClick={() => products.refetch()}>Retry</Button>}
        >
          {invoiceError(products.error)}
        </Alert>
      )}
    </div>
  );
}
const INVOICE_TAX_TYPES = ["GST", "CGST", "SGST", "IGST", "VAT", "Custom Tax"];
const INVOICE_STANDARD_RATES = [0, 5, 12, 18, 28];
const INVOICE_SPLIT_RATES = [0, 2.5, 6, 9, 14];

function applyInvoiceTaxRows(items = [], taxRows = []) {
  return (items || []).map((item, idx) => {
    const matching = (taxRows || []).filter(
      (row) => String(row.itemIndex) === String(idx) && row.taxType && row.taxRate !== "" && row.taxRate != null,
    );
    if (!matching.length) return item;
    const baseRate = Math.max(0, Number(item.taxRate) || 0);
    const extraRate = matching.reduce((sum, row) => sum + Math.max(0, Number(row.taxRate) || 0), 0);
    const entries = [
      ...(baseRate > 0 ? [{ taxType: item.taxType || "GST", taxRate: baseRate }] : []),
      ...matching.map((row) => ({ taxType: row.taxType, taxRate: Math.max(0, Number(row.taxRate) || 0) })).filter((e) => e.taxRate > 0),
    ];
    let combinedType = item.taxType || "GST";
    if (entries.length === 1) {
      combinedType = String(entries[0].taxType).trim().slice(0, 32);
    } else if (entries.length > 1) {
      const spaced = entries.map((e) => `${String(e.taxType).trim()} ${e.taxRate}%`).join(" + ");
      const compact = entries.map((e) => `${String(e.taxType).trim()} ${e.taxRate}%`).join("+");
      combinedType = spaced.length <= 32 ? spaced : (compact.length <= 32 ? compact : entries.map((e) => `${String(e.taxType).trim()} ${e.taxRate}`).join("+").slice(0, 32));
    }
    return {
      ...item,
      taxType: combinedType,
      taxRate: String(baseRate + extraRate),
    };
  });
}

export function InvoiceForm() {
  const { id } = useParams();
  const draftKey = `invoice:${id || 'new'}`;
  const draft = useFormDraft(draftKey);
  const navigate = useNavigate();
  const client = useQueryClient();
  const user = useInvoiceUser();
  const { selectedCurrencies = [] } = useRegionalSettings();
  const preferredCurrency = getBillingCurrencyPreference();
  const invoiceCurrencies = preferredCurrency && !selectedCurrencies.includes(preferredCurrency)
    ? [...selectedCurrencies, preferredCurrency]
    : selectedCurrencies;
  const defaultCurrency = preferredCurrency && invoiceCurrencies.includes(preferredCurrency)
    ? preferredCurrency
    : selectedCurrencies.length === 1 ? selectedCurrencies[0] : "";
  const [form, setForm] = useDraftState(draftKey, 'form', () => blankInvoice(defaultCurrency));
  const [taxRows, setTaxRows] = useDraftState(draftKey, 'taxRows', []);
  const [loaded, setLoaded] = useState(!id);
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState("");
  const [customerSearch, setCustomerSearch] = useState("");
  const [chargeId, setChargeId] = useState("");
  const [chargeNotice, setChargeNotice] = useState("");
  const [discountRuleId, setDiscountRuleId] = useState("");
  const [discountRuleNotice, setDiscountRuleNotice] = useState("");
  const [manualOverride, setManualOverride] = useState(false);
  const [overrideReason, setOverrideReason] = useState("");
  const guard = useRef(createSubmissionGuard());
  const term = useDebounced(customerSearch);
  const persisted = useQuery({
    queryKey: ["invoice", id],
    queryFn: () => invoiceService.get(id),
    enabled: Boolean(id) && user.permissions.view,
    retry: false,
    staleTime: 0,
  });
  useEffect(() => {
    setLoaded(!id);
    setErrors({});
    setError("");
  }, [id]);
  useEffect(() => {
    if (persisted.data && !loaded) {
      if (!draft.has('form')) setForm(formFromInvoice(persisted.data));
      setLoaded(true);
    }
  }, [persisted.data, loaded]);
  const customers = useQuery({
    queryKey: ["invoices", "customers", term],
    queryFn: () => invoiceService.customers(term),
    enabled: user.permissions.view,
    retry: false,
  });
  const customer = useQuery({
    queryKey: ["invoices", "customer", form.customerId],
    queryFn: () => invoiceService.customer(form.customerId),
    enabled: Boolean(form.customerId) && user.permissions.view,
    retry: false,
  });
  // The shared customer client returns a normalized billingAddress object.
  // Never display data for a previous selection or a failed customer request.
  const selectedCustomer =
    form.customerId && !customer.error &&
    String(customer.data?.id) === String(form.customerId)
      ? customer.data
      : null;
  const taxes = useQuery({
    queryKey: ["invoices", "taxes"],
    queryFn: () => invoiceService.taxes(),
    enabled: user.permissions.view,
    retry: false,
  });
  const discounts = useQuery({
    queryKey: ["invoices", "discount-settings"],
    queryFn: () => invoiceService.discountSettings(),
    enabled: user.permissions.view,
    retry: false,
  });
  const discountRulesQuery = useQuery({
    queryKey: ["invoices", "discount-rules"],
    queryFn: () =>
      typeof invoiceService.discountRules === "function"
        ? invoiceService.discountRules()
        : [],
    enabled: user.permissions.view,
    retry: false,
  });
  const charges = useQuery({
    queryKey: ["invoices", "charges"],
    queryFn: () => invoiceService.charges(),
    enabled: user.permissions.view,
    retry: false,
  });
  const numbering = useQuery({
    queryKey: ["numbering", "Invoice"],
    queryFn: () => numberingService.getSettings("Invoice"),
    enabled: user.permissions.view,
    retry: false,
    staleTime: 0,
  });
  const numberPreview = useQuery({
    queryKey: [
      "numbering",
      "invoice-preview",
      numbering.data,
      form.invoiceDate,
    ],
    queryFn: () =>
      numberingService.preview({
        ...numbering.data,
        date: `${form.invoiceDate}T00:00:00Z`,
      }),
    enabled: Boolean(numbering.data && form.invoiceDate),
    retry: false,
    staleTime: 0,
  });
  const blockers = financialBlockers(persisted.data || { items: form.items });
  const editable =
    loaded &&
    (!id || persisted.data?.status === "Draft") &&
    !blockers.length &&
    (id ? (user.permissions.edit || user.permissions.canEdit || user.permissions.manage) : (user.permissions.create || user.permissions.canCreate || user.permissions.manage));
  const hasSelectedProducts = form.items.some(item => Boolean(String(item.productId ?? '').trim()));
  const discountsActive = !discounts.data || discounts.data.status === "Active";
  const allowLineLevelDiscounts =
    discountsActive && discounts.data?.allowLineLevel !== false;
  const allowInvoiceLevelDiscounts =
    discountsActive && discounts.data?.allowInvoiceLevel !== false;
  const effectiveForm = useMemo(() => {
    const baseItems = allowLineLevelDiscounts
      ? (form.items || [])
      : (form.items || []).map((item) => ({ ...item, discountRate: "0" }));
    const itemsWithTaxes = applyInvoiceTaxRows(baseItems, taxRows);
    return {
      ...form,
      ...(allowInvoiceLevelDiscounts ? {} : { discountAmount: "0" }),
      items: itemsWithTaxes,
    };
  }, [form, taxRows, allowInvoiceLevelDiscounts, allowLineLevelDiscounts]);
  const valid = Object.keys(validateInvoice(effectiveForm)).length === 0;
  const debounceForm = useDebounced(effectiveForm, 350);
  const calculation = useQuery({
    queryKey: ["invoices", "calculation", debounceForm],
    queryFn: () => invoiceService.calculate(calculationDto(debounceForm)),
    enabled:
      editable && Object.keys(validateInvoice(debounceForm)).length === 0,
    retry: false,
    staleTime: 0,
  });
  const freshCalculation = debounceForm === effectiveForm ? calculation.data : null;
  const rawRates = Array.isArray(taxes.data)
    ? taxes.data
    : taxes.data?.taxRates || taxes.data?.TaxRates || [];
  const rates = rawRates.filter(
    (rate) =>
      rate.isActive !== false &&
      rate.status !== "Inactive" &&
      !rate.isCompound &&
      (!rate.applicationLevel ||
        ["Item", "Both"].includes(rate.applicationLevel)),
  );
  const addTaxRow = () => {
    setTaxRows((rows) => [
      ...rows,
      { id: `inv-tax-${Date.now()}-${Math.random()}`, itemIndex: "", taxType: "GST", taxRate: "", customTax: false },
    ]);
    setFeedback("Tax row added");
  };
  const updateTaxRow = (rowId, patch) => {
    setTaxRows((rows) =>
      rows.map((row) => {
        if (row.id !== rowId) return row;
        const next = { ...row, ...patch };
        if (patch.taxType !== undefined && patch.taxType !== row.taxType) {
          next.taxRate = "";
          next.customTax = false;
        }
        return next;
      }),
    );
  };
  const removeTaxRow = (rowId) => {
    setTaxRows((rows) => rows.filter((row) => row.id !== rowId));
  };
  const invoiceTaxBreakdown = useMemo(() => {
    const grouped = new Map();
    const addEntry = (taxType, rate, amount) => {
      if (!Number.isFinite(amount) || amount <= 0) return;
      const cleanType = String(taxType || "GST").trim() || "GST";
      const label = `${cleanType} (${Number(rate)}%)`;
      const existing = grouped.get(label) || { label, taxType: cleanType, taxRate: Number(rate), amount: 0 };
      existing.amount += amount;
      grouped.set(label, existing);
    };
    (form.items || []).forEach((item, idx) => {
      if (!item.productId) return;
      const calcLine = freshCalculation?.items?.[idx];
      const qty = Math.max(0, Number(item.quantity || 0));
      const unit = Math.max(0, Number(item.unitPrice || 0));
      const gross = qty * unit;
      const discRate = allowLineLevelDiscounts ? Math.max(0, Number(item.discountRate || 0)) : 0;
      const fallbackTaxable = Math.max(0, gross - (gross * discRate) / 100);
      const itemTaxable = calcLine?.taxableAmount != null ? Number(calcLine.taxableAmount) : fallbackTaxable;
      const baseRate = Math.max(0, Number(item.taxRate) || 0);
      if (baseRate > 0) {
        addEntry(item.taxType || "GST", baseRate, (itemTaxable * baseRate) / 100);
      }
      for (const row of taxRows) {
        if (String(row.itemIndex) !== String(idx)) continue;
        if (row.taxRate !== "" && row.taxRate != null) {
          const extraRate = Math.max(0, Number(row.taxRate) || 0);
          if (extraRate > 0) {
            addEntry(row.taxType || "GST", extraRate, (itemTaxable * extraRate) / 100);
          }
        }
      }
    });
    return [...grouped.values()];
  }, [form.items, taxRows, freshCalculation, allowLineLevelDiscounts]);
  const configuredCharges = (charges.data || []).filter(
    (charge) => charge.status === "Active",
  );
  const activeInvoiceRules = (discountRulesQuery.data || []).filter((rule) => {
    const isActive =
      rule.isActive !== false &&
      String(rule.status || "Active").toLowerCase() === "active";
    const scope = String(rule.scope ?? rule.applicationLevel ?? "Invoice");
    return isActive && scope !== "LineItem" && scope !== "Line Level" && rule.scope !== 1;
  });
  const currentSubtotal = useMemo(() => {
    if (calculation.data?.grossSubtotal != null) {
      return calculation.data.grossSubtotal;
    }
    return (form.items || []).reduce((sum, item) => {
      const qty = Number(item.quantity) || 0;
      const price = Number(item.unitPrice) || 0;
      return sum + Math.max(0, qty * price);
    }, 0);
  }, [calculation.data?.grossSubtotal, form.items]);
  const change = (key, value) => {
    setForm((previous) => ({ ...previous, [key]: value }));
    setErrors((previous) => ({ ...previous, [key]: "" }));
  };
  const handleInvoiceDateChange = (val) => {
    setForm((previous) => {
      const next = { ...previous, invoiceDate: val };
      if (!id && /^\d{4}-\d{2}-\d{2}$/.test(val)) {
        next.dueDate = getOneMonthLaterIso(val);
      }
      return next;
    });
    setErrors((previous) => ({
      ...previous,
      invoiceDate: "",
      ...(val && /^\d{4}-\d{2}-\d{2}$/.test(val) ? { dueDate: "" } : {}),
    }));
  };
  const changeItem = (index, key, value) => {
    if (key === "unitPrice") return;
    setForm((previous) => ({
      ...previous,
      items: previous.items.map((item, i) =>
        i === index ? { ...item, [key]: value } : item,
      ),
    }));
  };
  const moveItem = (index, direction) => {
    if (!editable || busy) return;
    const targetIndex = index + direction;
    if (targetIndex < 0 || targetIndex >= form.items.length) return;
    setForm((previous) => {
      const updated = [...previous.items];
      const temp = updated[index];
      updated[index] = updated[targetIndex];
      updated[targetIndex] = temp;
      return { ...previous, items: updated };
    });
    setFeedback(
      direction < 0
        ? `Line item ${index + 1} moved up`
        : `Line item ${index + 1} moved down`
    );
  };
  const removeLineItem = (index) => {
    if (!editable || busy) return;
    setForm((previous) => {
      if (previous.items.length <= 1) {
        return {
          ...previous,
          items: [blankItem()],
        };
      }
      return {
        ...previous,
        items: previous.items.filter((_, i) => i !== index),
      };
    });
    setFeedback(
      form.items.length <= 1 ? "Line item cleared" : `Line item ${index + 1} removed`
    );
  };
  const chooseCustomer = (value) => {
    change("customerId", value ? String(value.id) : "");
    if (value?.currency && !id) {
      change("currency", value.currency.toUpperCase());
    } else if (!id && !form.currency && defaultCurrency) {
      change("currency", defaultCurrency);
    }
  };
  const isDirty = useMemo(() => {
    if (!loaded) return false;
    const initial =
      id && persisted.data ? formFromInvoice(persisted.data) : blankInvoice();
    return (
      form.customerId !== initial.customerId ||
      form.invoiceDate !== initial.invoiceDate ||
      form.dueDate !== initial.dueDate ||
      form.currency !== initial.currency ||
      form.reference !== initial.reference ||
      form.notes !== initial.notes ||
      form.termsAndConditions !== initial.termsAndConditions ||
      form.discountAmount !== initial.discountAmount ||
      form.chargesAmount !== initial.chargesAmount ||
      form.includePayOnlineButton !== initial.includePayOnlineButton ||
      form.allowPartialPayments !== initial.allowPartialPayments ||
      form.minimumPaymentAmount !== initial.minimumPaymentAmount ||
      form.minimumPaymentPercentage !== initial.minimumPaymentPercentage ||
      form.items.length !== initial.items.length ||
      form.items.some((item, i) => {
        const initItem = initial.items[i];
        if (!initItem) return true;
        return (
          item.productId !== initItem.productId ||
          item.description !== initItem.description ||
          item.quantity !== initItem.quantity ||
          item.unitPrice !== initItem.unitPrice ||
          item.taxRate !== initItem.taxRate
        );
      })
    );
  }, [form, persisted.data, id, loaded]);
  useEffect(() => {
    const handleBeforeUnload = (event) => {
      if (isDirty && !busy) {
        event.preventDefault();
        event.returnValue = "";
      }
    };
    window.addEventListener("beforeunload", handleBeforeUnload);
    return () => window.removeEventListener("beforeunload", handleBeforeUnload);
  }, [isDirty, busy]);
  const handleLeave = (event) => {
    if (
      isDirty &&
      !window.confirm("You have unsaved changes. Discard changes and leave?")
    ) {
      event.preventDefault();
      return;
    }
    draft.clear();
  };
  useEffect(() => {
    if (
      !id &&
      customer.data &&
      form.customerId === String(customer.data.id)
    ) {
      if (
        customer.data.currency &&
        (!form.currency || !form.items.some((i) => i.productId))
      ) {
        change("currency", customer.data.currency.toUpperCase());
      }
    }
  }, [customer.data, form.customerId, id]);
  async function chooseProduct(index, option) {
    if (!guard.current.acquire()) return;
    setBusy(true);
    setError("");
    try {
      if (!option) {
        setForm((previous) => ({
          ...previous,
          items: previous.items.map((item, i) =>
            i === index ? blankItem() : item,
          ),
        }));
        return;
      }
      await invoiceService.validateProduct(option.id);
      const product = await invoiceService.product(option.id);
      const targetCurrency = form.currency || product.currency || defaultCurrency || "";
      if (!form.currency && targetCurrency) {
        change("currency", targetCurrency.toUpperCase());
      }
      const fullProduct = { ...(option || {}), ...(product || {}) };
      const item = productToItem(fullProduct, rates, targetCurrency);
      if (!allowLineLevelDiscounts) {
        item.discountRate = "0";
      }
      item.currency = targetCurrency;
      setForm((previous) => ({
        ...previous,
        currency: previous.currency || targetCurrency,
        items: previous.items.map((old, i) => (i === index ? item : old)),
      }));
      setErrors((previous) => {
        const next = { ...previous };
        delete next[`items.${index}.productId`];
        delete next[`items.${index}.unitPrice`];
        delete next[`items.${index}.quantity`];
        delete next[`items.${index}.taxRate`];
        delete next[`items.${index}.discountRate`];
        return next;
      });
    } catch (e) {
      setError(invoiceError(e));
    } finally {
      guard.current.release();
      setBusy(false);
    }
  }
  function applyDiscountRule(selectedRuleId) {
    setDiscountRuleId(selectedRuleId);
    setDiscountRuleNotice("");
    if (!selectedRuleId) return;
    const rule = activeInvoiceRules.find(
      (item) => String(item.id) === String(selectedRuleId),
    );
    if (!rule) return;
    const now = Date.now();
    if (rule.startDateUtc && Date.parse(rule.startDateUtc) > now) {
      setDiscountRuleNotice(`"${rule.name}" is not active yet.`);
      return;
    }
    if (rule.endDateUtc && Date.parse(rule.endDateUtc) < now) {
      setDiscountRuleNotice(`"${rule.name}" has expired.`);
      return;
    }
    if (
      rule.minInvoiceAmount != null &&
      currentSubtotal < Number(rule.minInvoiceAmount)
    ) {
      change("discountAmount", "0");
      setDiscountRuleNotice(
        `"${rule.name}" requires a minimum subtotal of ${money(rule.minInvoiceAmount, form.currency)} (applied ${money(0, form.currency)}).`,
      );
      return;
    }
    const isPct =
      String(rule.type || "").toLowerCase() === "percentage" || rule.type === 1;
    const rawDiscount = isPct
      ? (currentSubtotal * Number(rule.value || 0)) / 100
      : Number(rule.value || 0);
    const maxCap =
      rule.maxDiscountAmount != null ? Number(rule.maxDiscountAmount) : null;
    const finalDiscount =
      maxCap != null ? Math.min(rawDiscount, maxCap) : rawDiscount;
    const rounded = Math.round(Math.max(0, finalDiscount) * 100) / 100;
    change("discountAmount", String(rounded));
    if (maxCap != null && rawDiscount > maxCap) {
      setDiscountRuleNotice(
        `"${rule.name}" was capped at ${money(maxCap, form.currency)}.`,
      );
    }
  }
  async function applyCharge() {
    if (!editable || !hasSelectedProducts || !chargeId || !guard.current.acquire()) return;
    setBusy(true);
    setError("");
    setChargeNotice("");
    try {
      const selectedCharge = configuredCharges.find(
        (c) => String(c.id) === String(chargeId),
      );
      const result = await invoiceService.calculateCharges(
        currentSubtotal,
        [Number(chargeId)],
      );
      if (!Number.isFinite(result.totalCharges))
        throw new Error("Invalid charges calculation response.");
      change("chargesAmount", String(result.totalCharges));
      if (
        selectedCharge?.minInvoiceAmount != null &&
        currentSubtotal < Number(selectedCharge.minInvoiceAmount) &&
        Number(result.totalCharges) === 0
      ) {
        setChargeNotice(
          `"${selectedCharge.name}" applies only for subtotals of ${money(selectedCharge.minInvoiceAmount, form.currency)} or above (applied ${money(0, form.currency)}).`,
        );
      } else if (
        selectedCharge?.maxChargeAmount != null &&
        Number(result.totalCharges) >= Number(selectedCharge.maxChargeAmount)
      ) {
        setChargeNotice(
          `"${selectedCharge.name}" capped at configured maximum of ${money(selectedCharge.maxChargeAmount, form.currency)}.`,
        );
      }
    } catch (e) {
      setError(invoiceError(e));
    } finally {
      guard.current.release();
      setBusy(false);
    }
  }
  async function submitForm(event, shouldIssue = false) {
    if (event?.preventDefault) event.preventDefault();
    const validation = validateInvoice(effectiveForm);
    setErrors(validation);
    if (Object.keys(validation).length || !editable || !guard.current.acquire())
      return;
    setBusy(true);
    setError("");
    try {
      if (taxes.error || taxes.isPending)
        throw new Error("Load the tax settings before saving the invoice.");
      if (
        taxes.data?.pricesIncludeTax &&
        effectiveForm.items.some((item) => Number(item.taxRate) > 0)
      )
        throw new Error(
          "Inclusive tax pricing cannot be persisted by the current invoice backend.",
        );
      const currentCustomer = await invoiceService.customer(effectiveForm.customerId);
      if (
        currentCustomer.isActive === false ||
        String(currentCustomer.status).toLowerCase() === "inactive"
      )
        throw new Error("Select an active customer.");
      if (!effectiveForm.currency)
        throw new Error("Currency is required.");
      await Promise.all(
        effectiveForm.items.map((item) =>
          invoiceService.validateProduct(item.productId),
        ),
      );
      const computed = await invoiceService.calculate(calculationDto(effectiveForm));
      if (Number(effectiveForm.discountAmount) > 0) {
        const allowOverride =
          manualOverride && discounts.data?.allowManualOverride === true;
        if (allowOverride && discounts.data?.requireOverrideReason) {
          const minLen = Math.max(1, Number(discounts.data?.minimumReasonLength || 1));
          if (overrideReason.trim().length < minLen) {
            const reasonMsg = `Manual override requires an override reason of at least ${minLen} characters.`;
            setErrors((previous) => ({ ...previous, overrideReason: reasonMsg }));
            throw new Error(reasonMsg);
          }
        }
        const validation = await invoiceService.validateDiscount(
          effectiveForm.discountAmount,
          computed.grossSubtotal,
          ...(allowOverride
            ? [{ isManualOverride: true, overrideReason: overrideReason.trim() }]
            : []),
        );
        if (!validation.isValid) {
          const msg = validation.message || "Discount validation failed.";
          setErrors((previous) => ({ ...previous, discountAmount: msg }));
          throw new Error(msg);
        }
      }
      const saved = await invoiceService.save(
        id,
        invoiceDto(effectiveForm, Boolean(id), user.data?.tenantId),
      );

      if (shouldIssue) {
        if (!saved?.id) {
          throw new Error("Failed to save draft invoice before issuing.");
        }
        const issued = await invoiceService.issue(saved.id);
        draft.clear();
        await invalidateInvoices(client);
        navigate(`/invoices/${issued.id}`, {
          replace: true,
          state: {
            invoiceNotice: `Invoice created and issued successfully as ${issued.invoiceNumber || identifier(issued)}.`,
          },
        });
        return;
      }

      draft.clear();
      await invalidateInvoices(client);
      navigate(`/invoices/${saved.id}`, {
        replace: true,
        state: {
          invoiceNotice:
            "Draft saved. Totals and version are the values returned by the billing server.",
        },
      });
    } catch (e) {
      setError(invoiceError(e));
    } finally {
      guard.current.release();
      setBusy(false);
    }
  }
  async function reload() {
    if (busy) return;
    const result = await persisted.refetch();
    if (result.data && !result.error) {
      setForm(formFromInvoice(result.data));
      setError("");
      setErrors({});
      setLoaded(true);
    }
  }
  const field = (key, label, type = "text", extra = {}) => (
    <TextField
      placeholder={extra.placeholder || label}
      type={type}
      value={form[key]}
      onChange={(event) => change(key, event.target.value)}
      error={Boolean(errors[key])}
      {...(type === "date" ? { InputLabelProps: { shrink: true } } : {})}
      {...extra}
      inputProps={{ ...extra.inputProps, "aria-label": label }}
      helperText={errors[key] || extra.helperText}
    />
  );
  return (
    <InvoiceShell
      title={id ? "Edit Invoice" : "Create Invoice"}
      subtitle={
        id
          ? `Update draft invoice ${id}.`
          : "Create a new customer invoice with products, taxes and billing details."
      }
      actions={
        <Button
          component={Link}
          to={id ? `/invoices/${id}` : "/invoices"}
          variant="outlined"
          startIcon={<ArrowBack />}
          disabled={busy}
          onClick={handleLeave}
        >
          Back to invoices
        </Button>
      }
    >
      <InvoiceState
        loading={id ? persisted.isPending : false}
        error={persisted.error}
        retry={() => persisted.refetch()}
      />
      {loaded && id && persisted.data?.status !== "Draft" && (
        <Alert severity="warning">
          Only Draft invoices can be edited.{" "}
          <Link to={`/invoices/${id}`}>View invoice</Link>
        </Alert>
      )}
      {blockers.map((text) => (
        <Alert key={text} severity="warning">
          {text}
        </Alert>
      ))}
      {!user.isPending && !(id ? (user.permissions.edit || user.permissions.canEdit || user.permissions.manage) : (user.permissions.create || user.permissions.canCreate || user.permissions.manage)) && (
        <Alert severity="warning">
          You do not have permission to {id ? 'edit' : 'create'} invoices.
        </Alert>
      )}
      <form className="invoice-editor-form" onSubmit={(e) => submitForm(e, false)} noValidate>
        <fieldset className="invoice-fieldset" disabled={busy || !editable}>
          <section className="invoice-panel invoice-customer-panel">
            <div className="invoice-section-heading">
              <div>
                <h2>Customer &amp; invoice information</h2>
                <p>
                  Select a customer to load commercial terms, billing details and tax information.
                </p>
              </div>
            </div>
            <div className="invoice-customer-selection-row">
              <Autocomplete
                options={customers.data?.items || []}
                filterOptions={(values) => values}
                value={selectedCustomer}
                loading={customers.isFetching}
                getOptionLabel={(option) => option.name}
                isOptionEqualToValue={(a, b) => a.id === b.id}
                onInputChange={(_, value, reason) => {
                  if (reason === "input") setCustomerSearch(value);
                }}
                onChange={(_, value) => chooseCustomer(value)}
                renderInput={(params) => (
                  <TextField
                    {...params}
                    required
                    placeholder="Search registered customer by name or company..."
                    inputProps={{ ...params.inputProps, "aria-label": "Customer" }}
                    error={Boolean(errors.customerId)}
                    helperText={errors.customerId || "Select from registered active customers"}
                    InputProps={{
                      ...params.InputProps,
                      startAdornment: (
                        <>
                          <InputAdornment position="start">
                            <PersonOutline sx={{ color: "var(--secondary)", opacity: 0.8 }} />
                          </InputAdornment>
                          {params.InputProps.startAdornment}
                        </>
                      ),
                    }}
                  />
                )}
              />
            </div>
            {form.customerId && customer.isPending && (
              <p role="status">Loading customer billing details...</p>
            )}
            <InvoiceState
              error={customers.error || customer.error}
              retry={() => {
                customers.refetch();
                customer.refetch();
              }}
            />
            {selectedCustomer && (
              <div className="invoice-customer-card">
                <div className="invoice-customer-card-header">
                  <div className="invoice-customer-avatar">
                    {selectedCustomer.name?.charAt(0)?.toUpperCase() || "C"}
                  </div>
                  <div className="invoice-customer-meta">
                    <strong>{selectedCustomer.name}</strong>
                    <span>{selectedCustomer.email || "No email on record"}</span>
                  </div>
                  {selectedCustomer.taxId && (
                    <span className="invoice-tax-id-tag">Tax ID: {selectedCustomer.taxId}</span>
                  )}
                </div>
                <div className="invoice-customer-card-details">
                  <div className="invoice-customer-detail-group">
                    <span className="invoice-detail-label">Billing Address</span>
                    <p>
                      {[
                        selectedCustomer.billingAddress?.street,
                        selectedCustomer.billingAddress?.addressLine2,
                        selectedCustomer.billingAddress?.city,
                        selectedCustomer.billingAddress?.state,
                        selectedCustomer.billingAddress?.postalCode,
                        selectedCustomer.billingAddress?.country,
                      ]
                        .filter((part) => typeof part === "string" && part.trim())
                        .map((part) => part.trim())
                        .join(", ") || "No address supplied"}
                    </p>
                  </div>
                  <div className="invoice-customer-detail-group">
                    <span className="invoice-detail-label">Payment Terms</span>
                    <p>{selectedCustomer.paymentTerms || "Standard / Net 30"}</p>
                  </div>
                  <div className="invoice-customer-detail-group">
                    <span className="invoice-detail-label">Commercial Currency</span>
                    <p>{selectedCustomer.currency || form.currency || defaultCurrency || "NA"}</p>
                  </div>
                </div>
              </div>
            )}
            <div className="invoice-subheading-row">
              <h3 className="invoice-subheading">Invoice details</h3>
              <span className="invoice-subheading-hint">Dates, currency and legal reference</span>
            </div>
            <div className="invoice-form-grid invoice-details-grid">
              <div className="invoice-number-card" title="Advisory preview; assigned on issue">
                <div className="invoice-number-card-top">
                  <span className="invoice-number-label">Invoice Number</span>
                  <span className="invoice-auto-tag">Auto-Generated</span>
                </div>
                <div className="invoice-number-card-body">
                  <Tag className="invoice-number-icon" sx={{ fontSize: 18, color: "var(--secondary)" }} />
                  <span>{numberPreview.data?.fullPreview || "Auto-generated on issue"}</span>
                </div>
                <span className="invoice-number-hint">Advisory preview; assigned on issue</span>
              </div>
              <DateField
                label="Invoice date"
                required
                value={form.invoiceDate}
                onChange={handleInvoiceDateChange}
                error={Boolean(errors.invoiceDate)}
                helperText={errors.invoiceDate}
                disabled={busy || !editable}
              />
              <DateField
                label="Due date"
                required
                value={form.dueDate}
                onChange={(val) => change("dueDate", val)}
                error={Boolean(errors.dueDate)}
                helperText={errors.dueDate}
                disabled={busy || !editable}
              />
              {invoiceCurrencies.length > 0 ? (
                <TextField
                  select
                  required
                  label="Currency"
                  SelectProps={{ displayEmpty: true }}
                  inputProps={{ "aria-label": "Currency" }}
                  disabled={busy || !editable}
                  value={form.currency || ""}
                  onChange={(event) => change("currency", event.target.value)}
                  error={Boolean(errors.currency)}
                  helperText={id ? "Currency locked on existing draft." : errors.currency}
                  InputProps={{ readOnly: Boolean(id) }}
                >
                  {!form.currency && (
                    <MenuItem value="">
                      <em>Select Currency</em>
                    </MenuItem>
                  )}
                  {selectedCurrencies.map((c) => (
                    <MenuItem key={c} value={c}>
                      {c}
                    </MenuItem>
                  ))}
                </TextField>
              ) : (
                field("currency", "Currency", "text", {
                  required: true,
                  placeholder: "e.g. USD, EUR, INR",
                  inputProps: { maxLength: 3 },
                  InputProps: { readOnly: Boolean(id) },
                  helperText: id
                    ? "Currency locked on existing draft."
                    : errors.currency,
                })
              )}
              {field("reference", "Customer PO / Reference", "text", {
                placeholder: "e.g. PO-2026-001",
                InputProps: {
                  startAdornment: (
                    <InputAdornment position="start">
                      <ReceiptLongOutlined sx={{ color: "var(--secondary)", opacity: 0.8 }} />
                    </InputAdornment>
                  ),
                },
              })}
            </div>
            <InvoiceState
              error={numbering.error || numberPreview.error}
              retry={() => {
                numbering.refetch();
                if (form.invoiceDate) numberPreview.refetch();
              }}
            />
          </section>
          <section className="invoice-panel invoice-line-items-panel">
            <div className="invoice-section-heading">
              <div>
                <h2>Line items</h2>
                <p>
                  Select real products or services. Rates, taxes and totals reflect authoritative backend calculations.
                </p>
              </div>
              <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
                <Button
                  variant="outlined"
                  startIcon={<Add />}
                  disabled={!editable || !hasSelectedProducts}
                  onClick={addTaxRow}
                >
                  Add Tax
                </Button>
                <Button
                  variant="contained"
                  className="invoice-add-item-btn"
                  startIcon={<Add />}
                  onClick={() => {
                    setForm((previous) => ({
                      ...previous,
                      items: [...previous.items, blankItem()],
                    }));
                    setFeedback("Line item added");
                  }}
                >
                  Add Line Item
                </Button>
              </div>
            </div>
            <InvoiceState error={taxes.error} retry={() => taxes.refetch()} />
            <div className="invoice-table-scroll ibms-table-frame">
              <table className="invoice-table invoice-edit-table">
                <colgroup>
                  <col className="invoice-line-col-index" />
                  <col className="invoice-line-col-product" />
                  <col className="invoice-line-col-hsn" />
                  <col className="invoice-line-col-quantity" />
                  <col className="invoice-line-col-price" />
                  <col className="invoice-line-col-discount" />
                  <col className="invoice-line-col-tax-rate" />
                  <col className="invoice-line-col-tax-amount" />
                  <col className="invoice-line-col-total" />
                  <col className="invoice-line-col-actions" />
                </colgroup>
                <thead>
                  <tr>
                    <th>#</th>
                    <th>Product / Service &amp; description</th>
                    <th>HSN/SAC</th>
                    <th>Quantity</th>
                    <th>Unit Price</th>
                    <th>Discount</th>
                    <th>Tax Rate</th>
                    <th><span className="invoice-line-header-stack">Tax</span><span className="invoice-line-header-stack">Amount</span></th>
                    <th><span className="invoice-line-header-stack">Line</span><span className="invoice-line-header-stack">Total</span></th>
                    <th>Actions</th>
                  </tr>
                </thead>
                <tbody>
                  {form.items.map((item, index) => (
                    <tr key={index}>
                      <td>
                        <span className="invoice-row-index">{index + 1}</span>
                      </td>
                      <td>
                        <ProductSelect
                          item={item}
                          disabled={
                            busy ||
                            !editable ||
                            !form.currency ||
                            taxes.isPending ||
                            Boolean(taxes.error)
                          }
                          onSelect={(value) => chooseProduct(index, value)}
                          error={errors[`items.${index}.productId`]}
                        />
                        <TextField
                          size="small"
                          placeholder="Add item details (optional)"
                          inputProps={{ "aria-label": "Description" }}
                          value={item.description}
                          onChange={(event) =>
                            changeItem(index, "description", event.target.value)
                          }
                          error={Boolean(errors[`items.${index}.description`])}
                          helperText={errors[`items.${index}.description`]}
                        />
                        {item.taxCategory && !item.taxType && (
                          <small>
                            Tax category: {item.taxCategory}. Select a
                            configured rate.
                          </small>
                        )}
                      </td>
                      <td>
                        <TextField
                          size="small"
                          InputProps={{ readOnly: true, className: "invoice-readonly-input" }}
                          inputProps={{
                            "aria-label": "HSN/SAC",
                            readOnly: true,
                            tabIndex: -1,
                          }}
                          placeholder={item.productId ? "N/A" : "Auto-filled"}
                          value={item.hsnsac || ""}
                          disabled={busy || !editable}
                          title="HSN/SAC is auto-populated from product catalog"
                          error={Boolean(errors[`items.${index}.hsnsac`])}
                          helperText={errors[`items.${index}.hsnsac`]}
                        />
                        {item.unit && (
                          <span className="invoice-unit-badge">{item.unit}</span>
                        )}
                      </td>
                      <td>
                        <TextField
                          size="small"
                          required
                          type="number"
                          inputProps={{ min: 1, max: 999999, step: 1, "aria-label": "Quantity" }}
                          placeholder="1"
                          value={item.quantity}
                          onChange={(event) =>
                            changeItem(index, "quantity", event.target.value)
                          }
                          error={Boolean(errors[`items.${index}.quantity`])}
                          helperText={errors[`items.${index}.quantity`]}
                        />
                      </td>
                      <td>
                        <TextField
                          id={`invoice-line-unit-price-${index + 1}`}
                          size="small"
                          required
                          type="number"
                          InputProps={{ readOnly: true, className: "invoice-readonly-input" }}
                          inputProps={{
                            min: 0.01,
                            step: 0.01,
                            "aria-label": "Unit Price",
                            readOnly: true,
                            tabIndex: -1,
                          }}
                          placeholder={item.productId ? "0.00" : "Auto-filled"}
                          value={item.unitPrice}
                          disabled={busy || !editable}
                          title="Unit price is auto-populated from product catalog"
                          error={Boolean(errors[`items.${index}.unitPrice`])}
                          helperText={errors[`items.${index}.unitPrice`]}
                        />
                      </td>
                      <td>
                        <TextField
                          id={`invoice-line-discount-${index + 1}`}
                          size="small"
                          type="number"
                          placeholder="0"
                          disabled={!allowLineLevelDiscounts}
                          InputProps={{ readOnly: true, className: "invoice-readonly-input", endAdornment: <InputAdornment position="end">{item.discountType === "Percentage" || !item.discountType ? "%" : form.currency || "Currency"}</InputAdornment> }}
                          value={allowLineLevelDiscounts ? (item.discountRate ?? "") : "0"}
                          inputProps={{
                            min: 0,
                            max: item.discountType === "Percentage" ? 100 : 999999999,
                            step: 0.01,
                            "aria-label": "Discount",
                          }}
                          error={Boolean(errors[`items.${index}.discountRate`])}
                          helperText={
                            !allowLineLevelDiscounts
                              ? "Disabled in Discount Configuration"
                              : errors[`items.${index}.discountRate`] ||
                                (freshCalculation?.items?.[index]?.discountAmount > 0
                                  ? `-${money(freshCalculation.items[index].discountAmount, form.currency)}`
                                  : "")
                          }
                        />
                      </td>
                      <td>
                        <TextField
                          select
                          size="small"
                          className="invoice-tax-rate-select"
                          SelectProps={{
                            displayEmpty: true,
                            renderValue: (selected) => {
                              if (!selected) {
                                return (
                                  <span className="invoice-tax-rate-placeholder">
                                    Select tax
                                  </span>
                                );
                              }
                              const [taxType, taxRate] = String(selected).split("|");
                              const itemRateNum = Number(taxRate);
                              const matched =
                                rates.find(
                                  (r) =>
                                    Number(r.rate) === itemRateNum &&
                                    (!taxType ||
                                      String(r.taxType || r.type || "").toLowerCase() ===
                                        String(taxType).toLowerCase()),
                                ) || rates.find((r) => Number(r.rate) === itemRateNum);
                              const label = matched?.name
                                ? matched.name.includes("%")
                                  ? matched.name
                                  : `${matched.name} ${taxRate}%`
                                : `${taxType || "GST"} ${taxRate}%`;
                              return (
                                <span className="invoice-tax-rate-value">
                                  {label}
                                </span>
                              );
                            },
                          }}
                          inputProps={{ "aria-label": "Tax rate" }}
                          error={Boolean(errors[`items.${index}.taxRate`])}
                          helperText={errors[`items.${index}.taxRate`]}
                          value={
                            (() => {
                              if (item.taxRate === "" || item.taxRate == null) return "";
                              const itemRateNum = Number(item.taxRate);
                              const matched =
                                rates.find(
                                  (r) =>
                                    Number(r.rate) === itemRateNum &&
                                    (!item.taxType ||
                                      String(r.taxType || r.type || "").toLowerCase() ===
                                        String(item.taxType).toLowerCase()),
                                ) || rates.find((r) => Number(r.rate) === itemRateNum);
                              if (matched) {
                                return `${matched.taxType || matched.type || "GST"}|${matched.rate}`;
                              }
                              return `${item.taxType || "GST"}|${item.taxRate}`;
                            })()
                          }
                          disabled={Boolean(taxes.error) || taxes.isPending}
                          onChange={(event) => {
                            const val = event.target.value;
                            if (!val) {
                              setForm((previous) => ({
                                ...previous,
                                items: previous.items.map((old, i) =>
                                  i === index
                                    ? {
                                        ...old,
                                        taxType: "",
                                        taxRate: "",
                                      }
                                    : old,
                                ),
                              }));
                              return;
                            }
                            const [taxType, taxRate] = val.split("|");
                            setForm((previous) => ({
                              ...previous,
                              items: previous.items.map((old, i) =>
                                i === index
                                  ? {
                                      ...old,
                                      taxType: taxType || "GST",
                                      taxRate: taxRate || "",
                                    }
                                  : old,
                              ),
                            }));
                          }}
                        >
                          <MenuItem value="">No item tax</MenuItem>
                          {item.taxRate !== "" &&
                            item.taxRate != null &&
                            !rates.some(
                              (rate) => Number(rate.rate) === Number(item.taxRate),
                            ) && (
                              <MenuItem
                                value={`${item.taxType || "GST"}|${item.taxRate}`}
                              >
                                {item.taxType || "GST"} {item.taxRate}%
                              </MenuItem>
                            )}
                          {rates.map((rate) => {
                            const rateType = rate.taxType || rate.type || "GST";
                            return (
                              <MenuItem
                                key={rate.id || `${rateType}-${rate.rate}`}
                                value={`${rateType}|${rate.rate}`}
                              >
                                {rate.name || `${rateType} ${rate.rate}%`} / {rate.rate}%
                              </MenuItem>
                            );
                          })}
                        </TextField>
                      </td>
                      <td>
                        {freshCalculation?.items?.[index]?.taxAmount == null
                          ? "N/A"
                          : money(freshCalculation.items[index].taxAmount, form.currency)}
                      </td>
                      <td style={{ fontWeight: 700, color: "var(--primary)" }}>
                        {freshCalculation?.items?.[index]?.lineTotal == null
                          ? "N/A"
                          : money(freshCalculation.items[index].lineTotal, form.currency)}
                      </td>
                      <td className="invoice-line-actions-cell">
                        <div className="invoice-line-actions-wrap">
                          <Tooltip
                            title={
                              index === 0
                                ? "First item cannot be moved up"
                                : `Move line ${index + 1} up`
                            }
                          >
                            <span>
                              <IconButton
                                size="small"
                                aria-label={`Move line ${index + 1} up`}
                                disabled={busy || !editable || index === 0}
                                onClick={() => moveItem(index, -1)}
                                className="invoice-move-line-btn"
                              >
                                <ArrowUpward fontSize="small" />
                              </IconButton>
                            </span>
                          </Tooltip>

                          <Tooltip
                            title={
                              index === form.items.length - 1
                                ? "Last item cannot be moved down"
                                : `Move line ${index + 1} down`
                            }
                          >
                            <span>
                              <IconButton
                                size="small"
                                aria-label={`Move line ${index + 1} down`}
                                disabled={
                                  busy ||
                                  !editable ||
                                  index === form.items.length - 1
                                }
                                onClick={() => moveItem(index, 1)}
                                className="invoice-move-line-btn"
                              >
                                <ArrowDownward fontSize="small" />
                              </IconButton>
                            </span>
                          </Tooltip>

                          <Tooltip
                            title={
                              form.items.length <= 1
                                ? "Clear line item details"
                                : `Remove line ${index + 1}`
                            }
                          >
                            <span>
                              <IconButton
                                size="small"
                                aria-label={`Remove line ${index + 1}`}
                                className="invoice-delete-line-btn"
                                disabled={busy || !editable}
                                onClick={() => removeLineItem(index)}
                              >
                                <DeleteOutline fontSize="small" />
                              </IconButton>
                            </span>
                          </Tooltip>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            {errors.items && <Alert severity="error">{errors.items}</Alert>}
          </section>
          {taxRows.length > 0 && (
            <section className="invoice-panel">
              <div className="invoice-section-heading">
                <div>
                  <h2>Tax</h2>
                  <p>Add any number of tax rates (GST, CGST, SGST, IGST) per product.</p>
                </div>
                <Button variant="outlined" size="small" startIcon={<Add />} onClick={addTaxRow} disabled={!editable || !hasSelectedProducts}>
                  Add Tax
                </Button>
              </div>
              <div style={{ display: "grid", gap: 12 }}>
                {taxRows.map((row) => {
                  const selectedProducts = (form.items || [])
                    .map((item, idx) => ({ item, idx }))
                    .filter(({ item }) => Boolean(item.productId));
                  const fallbackRates = row.taxType === "CGST" || row.taxType === "SGST" ? INVOICE_SPLIT_RATES : INVOICE_STANDARD_RATES;
                  const configuredTypeRates = [...new Set(
                    rates
                      .filter((t) => String(t.type || t.taxType || "").toLowerCase() === String(row.taxType || "").toLowerCase())
                      .map((t) => Number(t.rate))
                      .filter((n) => Number.isFinite(n)),
                  )].sort((a, b) => a - b);
                  const rowRates = configuredTypeRates.length > 0 ? configuredTypeRates : fallbackRates;
                  return (
                    <div key={row.id} style={{ display: "grid", gridTemplateColumns: "minmax(180px, 2fr) minmax(140px, 1.2fr) minmax(140px, 1.2fr) auto", gap: 12, alignItems: "center" }}>
                      <TextField
                        select
                        size="small"
                        label="Product"
                        value={row.itemIndex}
                        disabled={!editable || busy}
                        onChange={(e) => updateTaxRow(row.id, { itemIndex: e.target.value })}
                      >
                        <MenuItem value="">Select product</MenuItem>
                        {selectedProducts.map(({ item, idx }) => (
                          <MenuItem key={idx} value={String(idx)}>
                            {item.description || item.productName || `Item ${idx + 1}`}
                          </MenuItem>
                        ))}
                      </TextField>
                      <TextField
                        select
                        size="small"
                        label="Tax Type"
                        value={row.taxType}
                        disabled={!editable || busy}
                        onChange={(e) => updateTaxRow(row.id, { taxType: e.target.value })}
                      >
                        {INVOICE_TAX_TYPES.map((type) => (
                          <MenuItem key={type} value={type}>{type}</MenuItem>
                        ))}
                      </TextField>
                      {row.customTax ? (
                        <TextField
                          size="small"
                          type="number"
                          label="Custom Rate (%)"
                          inputProps={{ min: 0, max: 100, step: 0.01 }}
                          value={row.taxRate}
                          disabled={!editable || busy}
                          onChange={(e) => updateTaxRow(row.id, { taxRate: e.target.value })}
                        />
                      ) : (
                        <TextField
                          select
                          size="small"
                          label="Tax Rate"
                          value={row.taxRate}
                          disabled={!editable || busy || !row.taxType}
                          onChange={(e) =>
                            e.target.value === "__custom__"
                              ? updateTaxRow(row.id, { customTax: true, taxRate: "" })
                              : updateTaxRow(row.id, { taxRate: e.target.value, customTax: false })
                          }
                        >
                          <MenuItem value="">Select rate</MenuItem>
                          {rowRates.map((rate) => (
                            <MenuItem key={rate} value={String(rate)}>{rate}%</MenuItem>
                          ))}
                          <MenuItem value="__custom__">Customize tax</MenuItem>
                        </TextField>
                      )}
                      <IconButton
                        size="small"
                        aria-label="Remove tax row"
                        onClick={() => removeTaxRow(row.id)}
                        disabled={!editable || busy}
                      >
                        <DeleteOutline fontSize="small" />
                      </IconButton>
                    </div>
                  );
                })}
              </div>
            </section>
          )}
          <div className="invoice-form-bottom">
            <div>
              <section className="invoice-panel invoice-adjustments-panel">
                <div className="invoice-section-heading">
                  <div>
                    <h2>Discounts &amp; additional charges</h2>
                  </div>
                  <Button
                    size="small"
                    variant="text"
                    component={Link}
                    to="/settings/discounts"
                    target="_blank"
                    rel="noopener noreferrer"
                    startIcon={<LocalOfferOutlined />}
                    sx={{ fontSize: "12.5px", fontWeight: 700 }}
                  >
                    Discount Configuration
                  </Button>
                </div>
                <InvoiceState
                  error={discounts.error || charges.error}
                  retry={() => {
                    discounts.refetch();
                    discountRulesQuery.refetch();
                    charges.refetch();
                  }}
                />
                {discounts.data &&
                  (discounts.data.status !== "Active" ||
                    discounts.data.allowInvoiceLevel === false) && (
                    <Alert severity="warning" sx={{ mb: 2 }}>
                      Invoice-level discounts are currently disabled in tenant
                      settings.{" "}
                      <Link
                        to="/settings/discounts"
                        target="_blank"
                        rel="noopener noreferrer"
                      >
                        Enable in Discount Configuration
                      </Link>
                    </Alert>
                  )}
                {discounts.data &&
                  discounts.data.status === "Active" &&
                  discounts.data.allowLineLevel === false && (
                    <Alert severity="info" sx={{ mb: 2 }}>
                      Line-level product discounts are currently disabled in
                      tenant settings.{" "}
                      <Link
                        to="/settings/discounts"
                        target="_blank"
                        rel="noopener noreferrer"
                      >
                        Manage in Discount Configuration
                      </Link>
                    </Alert>
                  )}
                <div className="invoice-form-grid invoice-charges-grid">
                  {field(
                    "discountAmount",
                    `Invoice discount (fixed${form.currency ? ` in ${form.currency}` : ""})`,
                    "number",
                    {
                      inputProps: { min: 0, step: 0.01 },
                      placeholder: "0.00",
                      InputLabelProps: { shrink: true },
                      disabled:
                        discounts.isPending ||
                        Boolean(discounts.error) ||
                        discounts.data?.status !== "Active" ||
                        discounts.data?.allowInvoiceLevel === false,
                    },
                  )}
                  {activeInvoiceRules.length > 0 && allowInvoiceLevelDiscounts && (
                    <div>
                      <TextField
                        select
                        fullWidth
                        label="Discount rule (optional)"
                        inputProps={{ "aria-label": "Discount rule" }}
                        value={discountRuleId}
                        onChange={(event) => applyDiscountRule(event.target.value)}
                        disabled={!editable || busy}
                        helperText={discountRuleNotice || "Select a configured promotion rule to calculate and apply the discount."}
                      >
                        <MenuItem value="">
                          <em>None (enter manually)</em>
                        </MenuItem>
                        {activeInvoiceRules.map((rule) => {
                          const isPct =
                            String(rule.type || "").toLowerCase() === "percentage" ||
                            rule.type === 1;
                          return (
                            <MenuItem key={rule.id} value={String(rule.id)}>
                              <div style={{ display: "flex", flexDirection: "column" }}>
                                <span style={{ fontWeight: 600 }}>
                                  {rule.name} ({isPct ? `${rule.value}%` : money(rule.value, form.currency)})
                                </span>
                                <span style={{ fontSize: "11.5px", color: "var(--secondary)", opacity: 0.85 }}>
                                  {rule.code}
                                  {rule.minInvoiceAmount != null ? ` • Min ${money(rule.minInvoiceAmount, form.currency)}` : ""}
                                  {rule.maxDiscountAmount != null ? ` • Cap ${money(rule.maxDiscountAmount, form.currency)}` : ""}
                                </span>
                              </div>
                            </MenuItem>
                          );
                        })}
                      </TextField>
                    </div>
                  )}
                  <div className="invoice-charge-apply-group">
                    <TextField
                      select
                      fullWidth
                      label="Configured charge"
                      inputProps={{ "aria-label": "Configured charge" }}
                      value={chargeId}
                      onChange={(event) => {
                        setChargeId(event.target.value);
                        setChargeNotice("");
                      }}
                      disabled={charges.isPending || Boolean(charges.error) || !editable}
                      SelectProps={{
                        renderValue: (selectedId) => {
                          if (!selectedId) return "No additional charge";
                          const selected = configuredCharges.find(
                            (c) => String(c.id) === String(selectedId)
                          );
                          if (!selected) return "No additional charge";
                          const rateLabel =
                            selected.calculationType === "Percentage"
                              ? `${selected.value}%`
                              : money(selected.value, form.currency);
                          return `${selected.name} (${rateLabel})`;
                        },
                      }}
                    >
                      <MenuItem value="">
                        <em>No additional charge</em>
                      </MenuItem>
                      {configuredCharges.map((charge) => (
                        <MenuItem key={charge.id} value={String(charge.id)}>
                          <div style={{ display: "flex", flexDirection: "column", width: "100%" }}>
                            <span style={{ fontWeight: 600 }}>{charge.name}</span>
                            <span
                              style={{
                                fontSize: "11.5px",
                                color: "var(--secondary)",
                                opacity: 0.85,
                              }}
                            >
                              {charge.calculationType === "Percentage"
                                ? `Percentage • ${charge.value}%`
                                : `Fixed • ${money(charge.value, form.currency)}`}
                              {charge.taxable ? " • Taxable" : ""}
                              {charge.minInvoiceAmount != null ? ` • Min ${money(charge.minInvoiceAmount, form.currency)}` : ""}
                              {charge.maxChargeAmount != null ? ` • Max ${money(charge.maxChargeAmount, form.currency)}` : ""}
                            </span>
                          </div>
                        </MenuItem>
                      ))}
                    </TextField>
                    <Button
                      variant="outlined"
                      onClick={applyCharge}
                      title={!hasSelectedProducts ? "Select a product or service before applying charges." : undefined}
                      disabled={
                        !hasSelectedProducts || !editable || !chargeId ||
                        charges.isPending ||
                        Boolean(charges.error) ||
                        busy
                      }
                      className="invoice-apply-charge-btn"
                    >
                      Apply charge
                    </Button>
                  </div>
                </div>
                {chargeNotice && (
                  <Alert severity="info" sx={{ mt: 1.5 }}>
                    {chargeNotice}
                  </Alert>
                )}
                {discountsActive &&
                  allowInvoiceLevelDiscounts &&
                  discounts.data?.allowManualOverride === true && (
                    <div className="invoice-override-controls" style={{ marginTop: 12 }}>
                      <FormControlLabel
                        control={
                          <Checkbox
                            checked={manualOverride}
                            disabled={!editable || busy}
                            onChange={(event) => {
                              setManualOverride(event.target.checked);
                              if (!event.target.checked) {
                                setOverrideReason("");
                                setErrors((previous) => ({
                                  ...previous,
                                  overrideReason: "",
                                }));
                              }
                            }}
                          />
                        }
                        label="Manual discount override"
                      />
                      {manualOverride && (
                        <TextField
                          fullWidth
                          size="small"
                          label="Override reason"
                          value={overrideReason}
                          disabled={!editable || busy}
                          required={Boolean(discounts.data?.requireOverrideReason)}
                          error={Boolean(errors.overrideReason)}
                          helperText={
                            errors.overrideReason ||
                            (discounts.data?.requireOverrideReason
                              ? `At least ${discounts.data?.minimumReasonLength || 1} characters required to exceed configured discount limits.`
                              : "Optional note explaining the manual discount override.")
                          }
                          onChange={(event) => {
                            setOverrideReason(event.target.value);
                            setErrors((previous) => ({
                              ...previous,
                              overrideReason: "",
                            }));
                          }}
                          sx={{ mt: 1 }}
                        />
                      )}
                    </div>
                  )}
              </section>
              <section className="invoice-panel invoice-notes-panel">
                <div className="invoice-section-heading">
                  <div>
                    <h2>Notes &amp; terms</h2>
                    <p>Customer remarks, payment instructions and terms of service.</p>
                  </div>
                </div>
                <div className="invoice-form-grid invoice-notes-grid">
                  {field("notes", "Notes & Remarks", "text", {
                    multiline: true,
                    minRows: 3,
                    placeholder: "Payment instructions, bank transfer details, or customer notes...",
                  })}
                  {field("termsAndConditions", "Terms & Conditions", "text", {
                    multiline: true,
                    minRows: 3,
                    placeholder: "Payment timeline, delayed payment interest, delivery conditions...",
                  })}
                </div>
              </section>
              <section className="invoice-panel invoice-notes-panel" aria-label="Customer Payment Options">
                <div className="invoice-section-heading">
                  <div>
                    <h2>Customer Payment Options</h2>
                    <p>Configure whether the customer can pay online and set full or partial payment constraints.</p>
                  </div>
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
                  <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '12px 16px', borderRadius: 10, background: '#FAF4EC', border: '1px solid #E8DCCE' }}>
                    <div>
                      <strong style={{ display: 'block', color: '#35271F', fontSize: 14 }}>Enable Online Payment</strong>
                      <small style={{ color: '#7E6B5C' }}>
                        {form.includePayOnlineButton !== false
                          ? 'Show Pay Now button in Customer Portal and invoice email.'
                          : 'Online payment disabled — customer can view/download invoice PDF only.'}
                      </small>
                    </div>
                    <Switch
                      checked={form.includePayOnlineButton !== false}
                      disabled={!editable || busy}
                      inputProps={{ 'aria-label': 'Enable Online Payment' }}
                      onChange={(e) => change('includePayOnlineButton', e.target.checked)}
                    />
                  </div>
                  {form.includePayOnlineButton !== false && (
                    <div style={{ padding: '14px 16px', borderRadius: 10, background: '#FFFCF9', border: '1px solid #E8DCCE' }}>
                      <strong style={{ display: 'block', marginBottom: 8, color: '#35271F', fontSize: 13 }}>Payment Mode</strong>
                      <RadioGroup
                        value={form.allowPartialPayments ? 'partial' : 'full'}
                        onChange={(e) => {
                          const isPartial = e.target.value === 'partial';
                          change('allowPartialPayments', isPartial);
                          if (!isPartial) {
                            change('minimumPaymentAmount', '');
                            change('minimumPaymentPercentage', '');
                          }
                        }}
                      >
                        <FormControlLabel
                          value="full"
                          disabled={!editable || busy}
                          control={<Radio size="small" />}
                          label="Full Payment Only — Customer must pay the entire outstanding balance"
                        />
                        <FormControlLabel
                          value="partial"
                          disabled={!editable || busy}
                          control={<Radio size="small" />}
                          label="Allow Partial Payment — Customer may pay an amount within configured limits"
                        />
                      </RadioGroup>
                      {form.allowPartialPayments && (
                        <div style={{ display: 'flex', gap: 12, flexWrap: 'wrap', marginTop: 12, paddingTop: 12, borderTop: '1px solid #EFE4D6' }}>
                          <TextField
                            select
                            size="small"
                            label="Minimum Payment Rule"
                            value={form.minimumPaymentType || 'amount'}
                            disabled={!editable || busy}
                            onChange={(e) => {
                              const nextType = e.target.value;
                              change('minimumPaymentType', nextType);
                              if (nextType === 'percentage') change('minimumPaymentAmount', '');
                              else change('minimumPaymentPercentage', '');
                            }}
                            sx={{ minWidth: 200 }}
                          >
                            <MenuItem value="amount">Fixed Minimum Amount ({form.currency || 'INR'})</MenuItem>
                            <MenuItem value="percentage">Minimum Percentage (%)</MenuItem>
                          </TextField>
                          {form.minimumPaymentType === 'percentage' ? (
                            <TextField
                              size="small"
                              type="number"
                              label="Minimum Payment (%)"
                              placeholder="e.g. 20"
                              value={form.minimumPaymentPercentage ?? ''}
                              disabled={!editable || busy}
                              inputProps={{ min: 0, max: 100, step: 0.01 }}
                              error={Boolean(errors.minimumPaymentPercentage)}
                              helperText={errors.minimumPaymentPercentage || 'Optional minimum percentage of invoice total'}
                              onChange={(e) => change('minimumPaymentPercentage', e.target.value)}
                              sx={{ minWidth: 220 }}
                            />
                          ) : (
                            <TextField
                              size="small"
                              type="number"
                              label={`Minimum Payment (${form.currency || 'INR'})`}
                              placeholder="e.g. 2000"
                              value={form.minimumPaymentAmount ?? ''}
                              disabled={!editable || busy}
                              inputProps={{ min: 0, step: 0.01 }}
                              error={Boolean(errors.minimumPaymentAmount)}
                              helperText={errors.minimumPaymentAmount || 'Optional minimum payable amount per transaction'}
                              onChange={(e) => change('minimumPaymentAmount', e.target.value)}
                              sx={{ minWidth: 220 }}
                            />
                          )}
                        </div>
                      )}
                    </div>
                  )}
                </div>
              </section>
            </div>
            <div>
              <InvoiceState
                loading={calculation.isFetching}
                error={valid ? calculation.error : null}
                retry={() => calculation.refetch()}
              />
              <InvoiceTotals
                calculation={freshCalculation}
                currency={form.currency}
                taxBreakdown={invoiceTaxBreakdown}
              />
            </div>
          </div>
          {error && (
            <Alert
              severity="error"
              sx={{ mt: 2.5, borderRadius: "10px" }}
              action={id && <Button onClick={reload}>Reload latest</Button>}
            >
              {error}
            </Alert>
          )}
          <div className="invoice-form-actions">
            <Button
              component={Link}
              to={id ? `/invoices/${id}` : "/invoices"}
              variant="outlined"
              onClick={handleLeave}
              className="invoice-btn-cancel"
            >
              Cancel
            </Button>
            <Button
              type="submit"
              variant="contained"
              startIcon={<SaveOutlined />}
              disabled={
                busy ||
                !editable ||
                calculation.isFetching ||
                Boolean(customer.error)
              }
              onClick={(e) => submitForm(e, false)}
              className="invoice-btn-save-draft"
            >
              Save Draft
            </Button>
          </div>
        </fieldset>
      </form>
      <FeedbackSnackbar message={feedback} onClose={() => setFeedback("")} />
    </InvoiceShell>
  );
}
export default InvoiceForm;
