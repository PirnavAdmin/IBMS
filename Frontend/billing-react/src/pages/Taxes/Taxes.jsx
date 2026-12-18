import { useNavbarSearch } from '../../hooks/useNavbarSearch';
import { SearchField } from '../../components/SearchField';
import { displayDate } from '../../utils/localDate';
import { FeedbackSnackbar } from "../../components/FeedbackSnackbar";
import { DashboardErrorState } from "../../components/dashboard/DashboardStates";
import "../../styles/Dashboard.css";
import { useRef, useState } from "react";
import { useDraftState, useFormDraft } from '../../context/FormDraftContext';
import {
  Link,
  Navigate,
  Route,
  Routes,
  useLocation,
  useNavigate,
  useParams,
} from "react-router-dom";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import Alert from '@mui/material/Alert';
import CircularProgress from '@mui/material/CircularProgress';
import MenuItem from '@mui/material/MenuItem';
import Select from '@mui/material/Select';
import Skeleton from '@mui/material/Skeleton';
import AccountTreeOutlined from '@mui/icons-material/AccountTreeOutlined';
import CheckCircleOutline from '@mui/icons-material/CheckCircleOutline';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import RemoveCircleOutline from '@mui/icons-material/RemoveCircleOutline';
import ArrowBack from '@mui/icons-material/ArrowBack';
import DeleteOutline from '@mui/icons-material/DeleteOutline';
import EditOutlined from '@mui/icons-material/EditOutlined';
import MoreVert from '@mui/icons-material/MoreVert';
import Menu from '@mui/material/Menu';
import Dialog from '@mui/material/Dialog';
import DialogTitle from '@mui/material/DialogTitle';
import DialogContent from '@mui/material/DialogContent';
import DialogActions from '@mui/material/DialogActions';
import Button from '@mui/material/Button';
import { DashboardHeader } from "../../components/dashboard/DashboardHeader";
import { taxService, taxError } from "../../services/taxService";
import { TAX_TYPES, TAX_DATE_MIN, TAX_DATE_MAX, emptyTax, validateTax, validateTaxName, validateTaxCode, validateTaxRate, getLiveTaxRateError, validateTaxDateFields, calculatePreview } from "./taxModel";
import "./TaxSettings.css";
import { SettingsPageHeader } from "../Settings/SettingsPageHeader";
import { useSearchDebounce } from "../../hooks/useSearchDebounce";
import { prioritizePrefix } from "../../utils/search";
const activeTaxService = taxService;
const taxQueryKey = ["tax-settings"];

const money = (value) =>
  new Intl.NumberFormat("en-IN", { style: "currency", currency: "INR" }).format(
    value,
  );
const useTaxes = () =>
  useQuery({
    queryKey: taxQueryKey,
    queryFn: activeTaxService.list,
    retry: false,
  });

function Field({
  name,
  label,
  value,
  onChange,
  options,
  error,
  required = false,
  type = "text",
  ...props
}) {
  return (
    <div className="tax-form-group">
      <label id={`tax-${name}-label`} htmlFor={`tax-${name}`}>
        {label}
        {required && <span aria-hidden="true"> *</span>}
      </label>
      {options ? (
        <Select
          className="tax-select"
          id={`tax-${name}`}
          labelId={`tax-${name}-label`}
          value={value}
          onChange={onChange}
          required={required}
          inputProps={{
            "aria-label": label,
            "aria-invalid": !!error,
            "aria-describedby": error ? `tax-${name}-error` : undefined,
          }}
          MenuProps={{
            PaperProps: { className: "tax-select-menu" },
            MenuListProps: { className: "tax-select-menu-list" },
          }}
          {...props}
        >
          {options.map((option) => (
            <MenuItem key={option} value={option}>
              {option || "Select an option"}
            </MenuItem>
          ))}
        </Select>
      ) : (
        <input
          id={`tax-${name}`}
          type={type}
          value={value}
          onChange={onChange}
          required={required}
          aria-invalid={!!error}
          aria-describedby={error ? `tax-${name}-error` : undefined}
          {...props}
        />
      )}
      {error && (
        <span className="tax-error" id={`tax-${name}-error`}>
          {error}
        </span>
      )}
    </div>
  );
}

function Preview() {
  const [values, setValues] = useState({
    amount: "1000",
    type: "GST",
    rate: "18",
    calculation: "Exclusive",
    transaction: "Intra-State",
  });
  const [rateBlurred, setRateBlurred] = useState(false);
  const change = (key) => (event) => {
    if (key === "rate") setRateBlurred(false);
    setValues((previous) => ({ ...previous, [key]: event.target.value }));
  };
  const previewRateError = String(values.rate ?? '').trim() === ''
    ? ''
    : (rateBlurred ? validateTaxRate(values.rate) : getLiveTaxRateError(values.rate));
  const result = calculatePreview(
    values.amount,
    values.rate,
    values.calculation,
    values.type,
    values.transaction,
  );
  return (
    <section className="tax-preview-card" aria-labelledby="tax-preview-title">
      <div className="tax-section-heading">
        <span className="tax-eyebrow">CALCULATION WORKSPACE</span>
        <h2 id="tax-preview-title">Tax Calculation Preview</h2>
        <p>Explore how tax affects an amount before configuring your rules.</p>
      </div>
      <div className="tax-preview-layout">
        <div className="tax-preview-controls">
          <Field
            name="preview-amount"
            label="Amount (INR)"
            type="number"
            min="0"
            max="1000000000000"
            step="1"
            value={values.amount}
            onChange={change("amount")}
          />
          <Field
            name="preview-type"
            label="Tax Type"
            options={TAX_TYPES}
            value={values.type}
            onChange={change("type")}
          />
          <Field
            name="preview-rate"
            label="Tax Rate (%)"
            type="text"
            inputMode="decimal"
            autoComplete="off"
            value={values.rate}
            error={previewRateError}
            onBlur={() => setRateBlurred(true)}
            onChange={change("rate")}
          />
          <Field
            name="preview-calculation"
            label="Calculation Method"
            options={["Exclusive", "Inclusive"]}
            value={values.calculation}
            onChange={change("calculation")}
          />
          {values.type === "GST" && (
            <Field
              name="preview-transaction"
              label="GST Transaction Type"
              options={["Intra-State", "Inter-State"]}
              value={values.transaction}
              onChange={change("transaction")}
            />
          )}
        </div>
        <div className="tax-breakdown" aria-live="polite" aria-atomic="true">
          {result ? (
            <>
              <div className="tax-breakdown-row">
                <span>Taxable Amount</span>
                <strong>{money(result.taxable)}</strong>
              </div>
              {result.lines.map((line) => (
                <div className="tax-breakdown-row" key={line.label}>
                  <span>{line.label}</span>
                  <span>{money(line.amount)}</span>
                </div>
              ))}
              <div className="tax-breakdown-row tax-total-tax">
                <span>
                  {values.calculation === "Inclusive"
                    ? "Included Tax"
                    : "Total Tax"}
                </span>
                <strong>{money(result.tax)}</strong>
              </div>
              <div className="tax-breakdown-row tax-grand-total">
                <span>Grand Total</span>
                <strong>{money(result.total)}</strong>
              </div>
            </>
          ) : (
            <p className="tax-error">
              Enter an amount from 0 to 1 trillion and a rate from 1 to 100%.
            </p>
          )}
        </div>
      </div>
    </section>
  );
}

function Loading() {
  return (
    <div
      className="tax-card"
      role="status"
      aria-label="Loading tax settings"
      aria-busy="true"
    >
      <Skeleton width="35%" height={40} />
      {[0, 1, 2, 3].map((i) => (
        <Skeleton key={i} height={55} />
      ))}
    </div>
  );
}
function LoadError({ query }) {
  return (
    <DashboardErrorState
      title="Unable to load tax settings"
      message={taxError(query.error)}
      onRetry={() => query.refetch()}
    />
  );
}
export function TaxList({ search, setSearch }) {
  useNavbarSearch(search, setSearch, 'Search taxes');
  const query = useTaxes();
  const { state } = useLocation();
  const term = useSearchDebounce(search).toLowerCase();
  const [type, setType] = useState("All");
  const [status, setStatus] = useState("All");
  const [notice, setNotice] = useState(() => state?.taxNotice || "");
  const [selectedTax, setSelectedTax] = useState(null);
  const [deletingTaxId, setDeletingTaxId] = useState(null);
  const [actionMenuAnchor, setActionMenuAnchor] = useState(null);
  const [actionMenuTax, setActionMenuTax] = useState(null);
  const [taxPendingDelete, setTaxPendingDelete] = useState(null);
  const taxes = query.data || [];
  const handleDeleteTax = async (tax) => {
    if (deletingTaxId != null) return;
    setDeletingTaxId(tax.id);
    try {
      await activeTaxService.delete(tax.id);
      if (String(selectedTax?.id) === String(tax.id)) setSelectedTax(null);
      await query.refetch();
      setNotice(`Tax rule "${tax.name}" deleted.`);
      return true;
    } catch (error) {
      setNotice(taxError(error));
      return false;
    } finally {
      setDeletingTaxId(null);
    }
  };
  const openSummary = (tone) => {
    setSearch("");
    setType("All");
    setStatus(tone === "active" ? "Active" : tone === "inactive" ? "Inactive" : "All");
    document.getElementById("tax-register")?.scrollIntoView({ behavior: "smooth", block: "start" });
    if (tone === "types") {
      window.setTimeout(() => document.getElementById("tax-filter-type")?.focus(), 180);
    }
  };
  const filtered = prioritizePrefix(
    taxes.filter(
      (tax) =>
        `${tax.name} ${tax.code}`.toLowerCase().includes(term) &&
        (type === "All" || tax.type === type) &&
        (status === "All" || tax.status === status),
    ),
    term,
    (tax) => [tax.name, tax.code],
  );
  return (
    <>
      <SettingsPageHeader
        title="Taxes & GST"
        description="Configure taxes used for invoice and billing calculations."
      >
        <Link className="tax-primary-btn" to="/settings/taxes/new">
          + Add Tax
        </Link>
      </SettingsPageHeader>
      {query.isPending ? (
        <Loading />
      ) : query.isError ? (
        <LoadError query={query} />
      ) : (
        <>
          <section className="tax-summary-grid" aria-label="Tax summary">
            {[
              {
                label: "Total Tax Rules",
                value: taxes.length,
                text: "Configured for billing",
                icon: <ReceiptLongOutlined />,
                tone: "total",
              },
              {
                label: "Active Taxes",
                value: taxes.filter((t) => t.status === "Active").length,
                text: "Ready to apply",
                icon: <CheckCircleOutline />,
                tone: "active",
              },
              {
                label: "Inactive Taxes",
                value: taxes.filter((t) => t.status === "Inactive").length,
                text: "Kept for history",
                icon: <RemoveCircleOutline />,
                tone: "inactive",
              },
              {
                label: "Tax Types",
                value: new Set(taxes.map((t) => t.type)).size,
                text: "Across all tax rules",
                icon: <AccountTreeOutlined />,
                tone: "types",
              },
            ].map((stat) => (
              <button
                type="button"
                className={`tax-summary-card tax-summary-${stat.tone}`}
                key={stat.label}
                onClick={() => openSummary(stat.tone)}
                aria-label={`${stat.label}: ${stat.value}. Show related tax rules.`}
              >
                <div className="tax-summary-top">
                  <span>{stat.label}</span>
                  <span className="tax-summary-icon" aria-hidden="true">
                    {stat.icon}
                  </span>
                </div>
                <strong>{stat.value}</strong>
                <small>{stat.text}</small>
              </button>
            ))}
          </section>
          <section className="tax-card" id="tax-register" tabIndex={-1}>
            <div className="tax-toolbar">
              <div className="tax-form-group">
                <label htmlFor="tax-search">Search Tax</label>
                <SearchField
                  id="tax-search"
                  className="tax-search-field"
                  name="search"
                  size="small"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder="Name or code"
                  type="search"
                  fullWidth
                />
              </div>
              <Field
                name="filter-type"
                label="Tax Type"
                options={["All", ...TAX_TYPES]}
                value={type}
                onChange={(e) => setType(e.target.value)}
              />
              <Field
                name="filter-status"
                label="Status"
                options={["All", "Active", "Inactive"]}
                value={status}
                onChange={(e) => setStatus(e.target.value)}
              />
            </div>
            {!taxes.length ? (
              <div className="tax-empty-state">
                <h2>No tax configurations found.</h2>
                <p>
                  Create your first tax rule to start configuring invoice taxes.
                </p>
                <Link className="tax-primary-btn" to="/settings/taxes/new">
                  + Add Tax
                </Link>
              </div>
            ) : !filtered.length ? (
              <div className="tax-empty-state">
                <h2>No matching records found.</h2>
                <button
                  className="tax-secondary-btn"
                  onClick={() => {
                    setSearch("");
                    setType("All");
                    setStatus("All");
                  }}
                >
                  Clear filters
                </button>
              </div>
            ) : (
              <div
                className="tax-table-container ibms-table-frame"
                tabIndex={0}
                role="region"
                aria-label="Tax configurations"
              >
                <table className="tax-table">
                  <thead>
                    <tr>
                      {[
                        "Tax Name",
                        "Tax Code",
                        "Tax Type",
                        "Rate",
                        "Calculation",
                        "Effective From",
                        "Effective To",
                        "Status",
                        "Actions",
                      ].map((label) => (
                        <th scope="col" key={label}>
                          {label}
                        </th>
                      ))}
                    </tr>
                  </thead>
                  <tbody>
                    {filtered.map((tax) => (
                      <tr key={tax.id}>
                        <th scope="row"><button type="button" className="tax-name-button" aria-expanded={selectedTax?.id === tax.id} onClick={() => setSelectedTax((current) => current?.id === tax.id ? null : tax)}>{tax.name}</button></th>
                        <td>{tax.code}</td>
                        <td>{tax.type}</td>
                        <td>{tax.rate}%</td>
                        <td>{tax.calculation}</td>
                        <td>{displayDate(tax.effectiveFrom)}</td>
                        <td>{tax.effectiveTo ? displayDate(tax.effectiveTo) : "No end date"}</td>
                        <td>
                          <span
                            className={`tax-status tax-status-${tax.status.toLowerCase()}`}
                          >
                            {tax.status}
                          </span>
                        </td>
                        <td>
                          <button
                            type="button"
                            className="tax-row-menu-trigger"
                            aria-label={`Actions for ${tax.name}`}
                            aria-haspopup="menu"
                            aria-expanded={actionMenuTax?.id === tax.id && Boolean(actionMenuAnchor)}
                            onClick={(event) => {
                              setActionMenuAnchor(event.currentTarget);
                              setActionMenuTax(tax);
                            }}
                          >
                            <MoreVert fontSize="small" />
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>
        </>
      )}
      <Menu
        anchorEl={actionMenuAnchor}
        open={Boolean(actionMenuAnchor && actionMenuTax)}
        onClose={() => { setActionMenuAnchor(null); setActionMenuTax(null); }}
        PaperProps={{ className: 'tax-row-actions-menu' }}
        MenuListProps={{ 'aria-label': `${actionMenuTax?.name || 'Tax'} actions`, dense: true }}
      >
        {actionMenuTax && <MenuItem component={Link} to={`/settings/taxes/${encodeURIComponent(actionMenuTax.id)}/edit`} onClick={() => { setActionMenuAnchor(null); setActionMenuTax(null); }}>
          <EditOutlined fontSize="small" /> Edit
        </MenuItem>}
        {actionMenuTax && <MenuItem disabled={deletingTaxId != null} onClick={() => {
          const tax = actionMenuTax;
          setActionMenuAnchor(null);
          setActionMenuTax(null);
          setTaxPendingDelete(tax);
        }}>
          <DeleteOutline fontSize="small" /> Delete
        </MenuItem>}
      </Menu>
      <Dialog
        open={Boolean(taxPendingDelete)}
        onClose={() => { if (deletingTaxId == null) setTaxPendingDelete(null); }}
        aria-labelledby="tax-delete-dialog-title"
        aria-describedby="tax-delete-dialog-description"
        PaperProps={{ className: 'tax-delete-dialog' }}
      >
        <DialogTitle id="tax-delete-dialog-title">Delete tax rule?</DialogTitle>
        <DialogContent id="tax-delete-dialog-description">
          {taxPendingDelete && <>Are you sure you want to delete <strong>{taxPendingDelete.name}</strong>? This action cannot be undone.</>}
        </DialogContent>
        <DialogActions>
          <Button disabled={deletingTaxId != null} onClick={() => setTaxPendingDelete(null)}>Cancel</Button>
          <Button
            color="error"
            variant="contained"
            disabled={deletingTaxId != null}
            onClick={async () => {
              if (!taxPendingDelete) return;
              const tax = taxPendingDelete;
              if (await handleDeleteTax(tax)) setTaxPendingDelete(null);
            }}
          >
            {deletingTaxId != null ? 'Deleting…' : 'Delete'}
          </Button>
        </DialogActions>
      </Dialog>
      {!query.isError && selectedTax && (
        <section className="tax-detail-panel" aria-label={`${selectedTax.name} details`} aria-live="polite">
          <div className="tax-detail-heading"><div><span className="tax-eyebrow">TAX RULE DETAILS</span><h2>{selectedTax.name}</h2></div><button type="button" className="tax-secondary-btn" onClick={() => setSelectedTax(null)}>Close</button></div>
          <dl className="tax-detail-grid">
            {[["Tax Code", selectedTax.code], ["Tax Type", selectedTax.type], ["Rate", `${selectedTax.rate}%`], ["Calculation", selectedTax.calculation], ["Effective From", displayDate(selectedTax.effectiveFrom)], ["Effective To", selectedTax.effectiveTo ? displayDate(selectedTax.effectiveTo) : "No end date"], ["Status", selectedTax.status]].map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value || "—"}</dd></div>)}
          </dl>
        </section>
      )}
      {!query.isError && <Preview />}
      <FeedbackSnackbar message={notice} onClose={() => setNotice("")} />
    </>
  );
}

function TaxForm({ initial, editing = false }) {
  const draftKey = `tax:${initial?.id || 'new'}`;
  const draft = useFormDraft(draftKey);
  const [values, setValues] = useDraftState(draftKey, 'values', () => initial || emptyTax());
  const [errors, setErrors] = useState({});
  const [badDateInputs, setBadDateInputs] = useState({ effectiveFrom: false, effectiveTo: false });
  const [submitError, setSubmitError] = useState("");
  const [saving, setSaving] = useState(false);
  const pending = useRef(false);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const submit = async (event) => {
    event.preventDefault();
    if (pending.current) return;
    const fromEl = typeof document !== "undefined" ? document.getElementById("tax-effectiveFrom") : null;
    const toEl = typeof document !== "undefined" ? document.getElementById("tax-effectiveTo") : null;
    const currentBadDates = {
      effectiveFrom: badDateInputs.effectiveFrom || Boolean(fromEl?.validity?.badInput),
      effectiveTo: badDateInputs.effectiveTo || Boolean(toEl?.validity?.badInput),
    };
    const validation = validateTax(values, currentBadDates);
    setErrors(validation);
    if (Object.keys(validation).length) {
      document.getElementById(`tax-${Object.keys(validation)[0]}`)?.focus();
      return;
    }
    pending.current = true;
    setSaving(true);
    setSubmitError("");
    try {
      await activeTaxService.save(values, initial?.id);
      draft.clear();
      await queryClient.invalidateQueries({ queryKey: taxQueryKey });
      navigate("/settings/taxes", {
        state: {
          taxNotice: editing
            ? "Tax updated successfully."
            : "Tax created successfully.",
        },
      });
    } catch (error) {
      setSubmitError(taxError(error));
    } finally {
      pending.current = false;
      setSaving(false);
    }
  };
  const fields = [
    ["name", "Tax Name"],
    ["code", "Tax Code"],
    ["type", "Tax Type", TAX_TYPES],
    ["rate", "Rate (%)", null, "text"],
    ["calculation", "Calculation Method", ["Inclusive", "Exclusive"]],
    ["effectiveFrom", "Effective From", null, "date"],
    ["effectiveTo", "Effective To", null, "date"],
    ["status", "Status", ["Active", "Inactive"]],
  ];
  return (
    <>
      <header className="tax-settings-header">
        <div className="tax-form-header-content">
          <div className="tax-back-action">
            <Link className="tax-settings-back" to="/settings/taxes">
              <ArrowBack fontSize="small" aria-hidden="true" />
              <span>Back to Taxes</span>
            </Link>
          </div>
          <h1>{editing ? "Edit Tax" : "Add Tax"}</h1>
          <p>Define a tax rule for invoice and billing calculations.</p>
        </div>
      </header>
      <form className="tax-card tax-form" onSubmit={submit} noValidate>
        <div className="tax-form-heading">
          <div>
            <span className="tax-eyebrow">TAX CONFIGURATION</span>
            <h2>{editing ? "Update tax details" : "Create tax rule"}</h2>
          </div>
          <p className="tax-form-hint">Fields marked * are required.</p>
        </div>
        <fieldset disabled={saving}>
          <div className="tax-form-grid">
            {fields.map(([name, label, options, type]) => (
              <Field
                key={name}
                name={name}
                label={label}
                options={options ? ["", ...options] : undefined}
                type={type}
                value={values[name]}
                required={name !== "effectiveTo"}
                error={errors[name]}
                onBlur={(event) => {
                  if (name === "name" && values.name) {
                    const err = validateTaxName(values.name);
                    if (err) setErrors((previous) => ({ ...previous, name: err }));
                  } else if (name === "code" && values.code) {
                    const err = validateTaxCode(values.code);
                    if (err) setErrors((previous) => ({ ...previous, code: err }));
                  } else if (name === "rate" && String(values.rate ?? '').trim() !== '') {
                    const err = validateTaxRate(values.rate);
                    if (err) setErrors((previous) => ({ ...previous, rate: err }));
                  } else if (type === "date") {
                    const badInput = Boolean(event?.target?.validity?.badInput);
                    const nextBad = { ...badDateInputs, [name]: badInput };
                    setBadDateInputs(nextBad);
                    const hasValue = String(values[name] ?? "").trim() !== "";
                    if (badInput || hasValue || errors.effectiveFrom || errors.effectiveTo) {
                      const dateErrors = validateTaxDateFields(values, {
                        requireFrom: Boolean(errors.effectiveFrom) && !String(values.effectiveFrom ?? "").trim() && !badInput,
                        badInputs: nextBad,
                        live: false,
                      });
                      setErrors((previous) => ({
                        ...previous,
                        effectiveFrom: dateErrors.effectiveFrom,
                        effectiveTo: dateErrors.effectiveTo,
                      }));
                    }
                  }
                }}
                onChange={(event) => {
                  const val = event.target.value;
                  setValues((previous) => ({
                    ...previous,
                    [name]: val,
                  }));
                  if (name === "name" && errors.name) {
                    const err = validateTaxName(val);
                    setErrors((previous) => ({ ...previous, name: err || undefined }));
                  } else if (name === "code" && errors.code) {
                    const err = validateTaxCode(val);
                    setErrors((previous) => ({ ...previous, code: err || undefined }));
                  } else if (name === "rate") {
                    const err = getLiveTaxRateError(val);
                    setErrors((previous) => ({ ...previous, rate: err || undefined }));
                  } else if (type === "date") {
                    const badInput = Boolean(event.target.validity?.badInput);
                    const nextValues = { ...values, [name]: val };
                    const nextBad = { ...badDateInputs, [name]: badInput };
                    setBadDateInputs(nextBad);
                    const dateErrors = validateTaxDateFields(nextValues, {
                      requireFrom: false,
                      badInputs: errors[name] ? nextBad : { ...nextBad, [name]: false },
                      live: !errors[name],
                    });
                    setErrors((previous) => ({
                      ...previous,
                      effectiveFrom: dateErrors.effectiveFrom,
                      effectiveTo: dateErrors.effectiveTo,
                    }));
                  } else {
                    setErrors((previous) => ({ ...previous, [name]: undefined }));
                  }
                }}
                {...(name === "rate"
                  ? { inputMode: "decimal", autoComplete: "off" }
                  : type === "date"
                  ? {
                      min: TAX_DATE_MIN,
                      max: TAX_DATE_MAX,
                      onInput: (event) => {
                        const rawVal = event.target.value;
                        const badInput = Boolean(event.target.validity?.badInput);
                        if (badDateInputs[name] !== badInput) {
                          const nextBad = { ...badDateInputs, [name]: badInput };
                          setBadDateInputs(nextBad);
                          if (!badInput) {
                            const nextValues = { ...values, [name]: rawVal };
                            const dateErrors = validateTaxDateFields(nextValues, {
                              requireFrom: false,
                              badInputs: nextBad,
                              live: true,
                            });
                            setErrors((previous) => ({
                              ...previous,
                              effectiveFrom: dateErrors.effectiveFrom,
                              effectiveTo: dateErrors.effectiveTo,
                            }));
                          }
                        }
                      },
                    }
                  : type === "number"
                  ? { min: 0, step: 1 }
                  : {})}
              />
            ))}
          </div>
        </fieldset>
        {submitError && <Alert severity="error">{submitError}</Alert>}
        <div className="tax-form-actions">
          <button
            className="tax-secondary-btn"
            type="button"
            disabled={saving}
            onClick={() => { draft.clear(); navigate("/settings/taxes"); }}
          >
            Cancel
          </button>
          <button className="tax-primary-btn" type="submit" disabled={saving}>
            {saving && <CircularProgress size={16} color="inherit" />}
            {saving ? "Saving…" : editing ? "Update Tax" : "Save Tax"}
          </button>
        </div>
      </form>
    </>
  );
}
function EditTax() {
  const { id } = useParams();
  const query = useTaxes();
  if (query.isPending) return <Loading />;
  if (query.isError)
    return (
      <>
        <Link className="tax-edit" to="/settings/taxes">
          ← Tax Settings
        </Link>
        <LoadError query={query} />
      </>
    );
  const tax = query.data.find((item) => String(item.id) === id);
  return tax ? (
    <TaxForm key={id} initial={tax} editing />
  ) : (
    <div className="tax-card">
      <h1>Tax rule not found</h1>
      <Link to="/settings/taxes">Back to Tax Settings</Link>
    </div>
  );
}
export function Taxes({ embedded = false }) {
  const [search, setSearch] = useState("");
  const navigate = useNavigate();
  const signOut = () => {
    localStorage.removeItem("billing_auth_token");
    localStorage.removeItem("billing_auth_user");
    navigate("/login");
  };
  return (
    <div className="tax-module">
      {!embedded && <DashboardHeader
        searchQuery={search}
        onSearch={setSearch}
        onSignOut={signOut}
      />}
      <main className="tax-settings-page">
        <Routes>
          <Route
            index
            element={<TaxList search={search} setSearch={setSearch} />}
          />
          <Route path="new" element={<TaxForm />} />
          <Route path=":id/edit" element={<EditTax />} />
          <Route path="*" element={<Navigate to="/settings/taxes" replace />} />
        </Routes>
      </main>
    </div>
  );
}
