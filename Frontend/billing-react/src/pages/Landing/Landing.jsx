import { BrandName, BRAND_FULL_NAME } from '../../components/BrandName';
import { useAppBranding } from '../../hooks/useAppBranding';
import React, { useState, useEffect, useRef } from 'react';
import AppBar from '@mui/material/AppBar';
import Toolbar from '@mui/material/Toolbar';
import Typography from '@mui/material/Typography';
import Button from '@mui/material/Button';
import Container from '@mui/material/Container';
import Grid from '@mui/material/Grid';
import Box from '@mui/material/Box';
import ArrowForward from '@mui/icons-material/ArrowForward';
import CheckCircle from '@mui/icons-material/CheckCircle';
import CreditCard from '@mui/icons-material/CreditCard';
import AccountBalance from '@mui/icons-material/AccountBalance';
import QrCode2 from '@mui/icons-material/QrCode2';
import Payments from '@mui/icons-material/Payments';
import Email from '@mui/icons-material/Email';
import Check from '@mui/icons-material/Check';
import AccountBalanceWallet from '@mui/icons-material/AccountBalanceWallet';
import ReceiptLong from '@mui/icons-material/ReceiptLong';
import { useAuthNav } from 'billing-react';
import { InvoiceBillingLogo } from '../../components/InvoiceBillingLogo';
import { HeroMockup } from './HeroMockup';
import { TaxInvoiceSheet } from './TaxInvoiceSheet';
import invoiceWorkspaceImage from '../../assets/login_office_bg.jpg';
import gstInvoiceCreationImg from '../../assets/features/gst_invoice_creation.jpg';
import paymentRecordingImg from '../../assets/features/payment_recording.jpg';
import invoiceEmailPdfImg from '../../assets/features/invoice_email_pdf.jpg';
import invoiceRecordsImg from '../../assets/features/invoice_records.jpg';
import {
  INVOICE_TEMPLATES,
  PAYMENT_MODES,
} from './landingData';
import '../../styles/Landing.css';

const PAYMENT_ICONS = {
  card: <CreditCard sx={{ fontSize: 20 }} />,
  upi: <QrCode2 sx={{ fontSize: 20 }} />,
  netbanking: <AccountBalance sx={{ fontSize: 20 }} />,
  bankTransfer: <AccountBalanceWallet sx={{ fontSize: 20 }} />,
};

const CHANNEL_ICONS = {
  email: <Email sx={{ fontSize: 24, color: '#9A4F2F' }} />,
};

const LANDING_FEATURE_CARDS = [
  {
    icon: <ReceiptLong />,
    title: 'GST invoice creation',
    description: 'Prepare invoices with customer, item, and tax details.',
    image: gstInvoiceCreationImg,
    imagePosition: 'center center',
    accent: '#9A4F2F',
    titleColor: '#5E2B16',
    bg: '#FDF3ED',
    border: '#E9CBB9',
    iconBg: '#FAF0EA',
  },
  {
    icon: <Payments />,
    title: 'Payment recording',
    description: 'Record received payments against their invoices.',
    image: paymentRecordingImg,
    imagePosition: 'center center',
    accent: '#A96B16',
    titleColor: '#643E0C',
    bg: '#FEF8EC',
    border: '#EED7A8',
    iconBg: '#FDF3DF',
  },
  {
    icon: <Email />,
    title: 'Invoice PDFs by email',
    description: 'Send invoice PDFs and optionally include a payment link.',
    image: invoiceEmailPdfImg,
    imagePosition: 'center center',
    accent: '#276749',
    titleColor: '#1A4732',
    bg: '#EEF7F1',
    border: '#BFE0CB',
    iconBg: '#E6F4EB',
  },
  {
    icon: <AccountBalanceWallet />,
    title: 'Invoice and payment records',
    description: 'Review saved records, details, and payment status.',
    image: invoiceRecordsImg,
    imagePosition: 'center center',
    accent: '#3B4D7A',
    titleColor: '#243050',
    bg: '#F1F4FA',
    border: '#C8D3E8',
    iconBg: '#E7ECF7',
  },
];

const useScrollReveal = (rootRef) => {
  useEffect(() => {
    const root = rootRef.current;
    if (!root || !('IntersectionObserver' in window) || window.matchMedia('(prefers-reduced-motion: reduce)').matches) return undefined;

    const targets = root.querySelectorAll('[data-scroll-reveal]');
    root.classList.add('scroll-reveal-enabled');
    targets.forEach(target => target.classList.add('scroll-reveal-pending'));

    const observer = new IntersectionObserver((entries, currentObserver) => {
      entries.forEach(entry => {
        if (!entry.isIntersecting) return;
        entry.target.classList.add('scroll-reveal-visible');
        entry.target.classList.remove('scroll-reveal-pending');
        currentObserver.unobserve(entry.target);
      });
    }, { threshold: 0, rootMargin: '0px' });

    // Observe on the next frame so the pending state is painted before an
    // initially visible section is revealed. This makes the hero animate on
    // a fresh load as well as sections entering during scroll.
    let observeFrame = 0;
    const revealFrame = window.requestAnimationFrame(() => {
      observeFrame = window.requestAnimationFrame(() => {
        targets.forEach(target => observer.observe(target));
      });
    });
    return () => {
      window.cancelAnimationFrame(revealFrame);
      window.cancelAnimationFrame(observeFrame);
      observer.disconnect();
      root.classList.remove('scroll-reveal-enabled');
      targets.forEach(target => {
        target.classList.remove('scroll-reveal-pending', 'scroll-reveal-visible');
      });
    };
  }, [rootRef]);
};

export const Landing = () => {
  const { handleNav, isExiting } = useAuthNav();
  const appBranding = useAppBranding();
  const landingTitle = (appBranding.appBrandName || '').trim() || 'IBMS';
  const landingCaption = (appBranding.appBrandSubtitle || '').trim() || BRAND_FULL_NAME;
  const [selectedPayment, setSelectedPayment] = useState('upi');
  const [selectedTemplate, setSelectedTemplate] = useState(null);
  const [showNavbar, setShowNavbar] = useState(true);
  const [isScrolled, setIsScrolled] = useState(false);
  const landingRootRef = useRef(null);

  useScrollReveal(landingRootRef);

  useEffect(() => {
    let lastScrollY = window.scrollY;
    const handleScroll = () => {
      const currentScrollY = window.scrollY;
      setIsScrolled(currentScrollY > 40);
      if (currentScrollY <= 60) {
        setShowNavbar(true);
      } else if (currentScrollY > lastScrollY && currentScrollY > 120) {
        setShowNavbar(false);
      } else if (currentScrollY < lastScrollY) {
        setShowNavbar(true);
      }
      lastScrollY = currentScrollY;
    };
    window.addEventListener('scroll', handleScroll, { passive: true });
    return () => window.removeEventListener('scroll', handleScroll);
  }, []);

  const handleSignIn = () => handleNav('/login');

  return (
    <Box ref={landingRootRef} id="top" className={`landing-root ${isExiting ? 'page-exit-active' : 'page-enter-active'}`}>
      {/* Dynamic Fintech Ambient Background */}
      <div className="landing-bg-container" aria-hidden="true">
        <div className="landing-bg-photo" />
        <div className="landing-bg-grid" />
        <div className="landing-bg-orb orb-primary" />
        <div className="landing-bg-orb orb-cyan" />
        <div className="landing-bg-orb orb-amber" />
        <div className="landing-bg-orb orb-purple" />
        <svg className="landing-bg-waves" viewBox="0 0 1440 900" fill="none" preserveAspectRatio="none">
          <path d="M-100,160 C320,40 760,380 1540,120" stroke="rgba(154, 79, 47, 0.20)" strokeWidth="2.5" strokeLinecap="round" />
          <path d="M-100,280 C420,120 860,480 1540,240" stroke="rgba(223, 162, 75, 0.15)" strokeWidth="2" strokeLinecap="round" />
          <path d="M-100,420 C360,260 820,620 1540,360" stroke="rgba(154, 79, 47, 0.14)" strokeWidth="1.8" strokeLinecap="round" />
          <circle cx="320" cy="160" r="4" fill="rgba(154, 79, 47, 0.35)" />
          <circle cx="780" cy="390" r="3.5" fill="rgba(223, 162, 75, 0.3)" />
          <circle cx="1180" cy="220" r="4" fill="rgba(154, 79, 47, 0.35)" />
        </svg>
      </div>

      {/* 1. Show-On-Scroll Smart Navbar */}
      <AppBar
        position="fixed"
        elevation={0}
        className={`swipe-navbar ${showNavbar ? 'navbar-visible' : 'navbar-hidden'} ${isScrolled ? 'navbar-scrolled' : 'navbar-top'}`}
      >
        <Container maxWidth="lg">
          <Toolbar disableGutters className="swipe-toolbar">
            <Box component="a" href="#top" className="swipe-brand" aria-label={`${landingTitle} home`}>
              <InvoiceBillingLogo />
              <Box>
                <Typography variant="h6" className="swipe-brand-title">
                  {landingTitle}
                </Typography>
                <Typography variant="caption" className="swipe-brand-caption" title={landingCaption}>
                  {landingCaption}
                </Typography>
              </Box>
            </Box>

            <Box className="navbar-center-links">
              <a className="nav-link" href="#templates">Invoices</a>
              <a className="nav-link" href="#payments">Payments</a>
              <a className="nav-link" href="#share">Email invoices</a>
              <a className="nav-link" href="#inventory">Records</a>
            </Box>

            <Box sx={{ display: 'flex', alignItems: 'center', gap: 2 }}>
              <Button variant="contained" onClick={handleSignIn} endIcon={<ArrowForward sx={{ fontSize: 16 }} />} className="nav-signup-btn">
                Sign in
              </Button>
            </Box>
          </Toolbar>
        </Container>
      </AppBar>

      {/* 2. Hero Section */}
      <Box component="section" className="swipe-hero-section">
        <Container maxWidth="lg">
          <Grid container spacing={5} alignItems="center">
            <Grid item xs={12} md={6.5} data-scroll-reveal="fade-right" data-scroll-duration="2000">
              <div className="hero-safe-pill">
                <ReceiptLong sx={{ fontSize: 17 }} />
                <span>GST invoicing and payment tracking in one place</span>
              </div>

              <Typography variant="h1" className="swipe-hero-title">
                Simple Invoicing.<br />
                <span className="hero-accent-text">Easy Payments.</span>
              </Typography>

              <Typography variant="body1" className="swipe-hero-desc">
                Create GST invoices, record customer payments, and email invoice PDFs with an optional online payment link.
              </Typography>

              <Box className="hero-cta-row">
                <Button
                  variant="contained"
                  size="large"
                  href="#payments"
                  endIcon={<ArrowForward />}
                  className="hero-main-btn"
                >
                  Explore Payments
                </Button>
                <Button
                  variant="outlined"
                  size="large"
                  href="#templates"
                  className="hero-secondary-btn"
                >
                  View Sample Invoices
                </Button>
              </Box>

              <div className="hero-trust-bar">
                <span className="trust-heart" aria-hidden="true">✓</span>
                <span className="trust-text">Invoice records, payment records, and customer-ready PDFs</span>
              </div>
            </Grid>

            {/* Right: Hero Interactive Visual Mockup */}
            <Grid item xs={12} md={5.5} data-scroll-reveal="fade-left" data-scroll-duration="2000">
              <HeroMockup />
            </Grid>
          </Grid>
        </Container>
      </Box>

      <Box component="section" className="landing-trust-strip" aria-label="IBMS product capabilities">
        <Container maxWidth="lg">
          <div className="landing-trust-items">
            {['GST invoice creation', 'Payment recording', 'Invoice PDF by email', 'UPI and bank transfer'].map((item, index) => (
              <div
                className="landing-trust-item"
                key={item}
                style={{ '--trust-order': index }}
              >
                <CheckCircle sx={{ fontSize: 18 }} />
                <span>{item}</span>
              </div>
            ))}
          </div>
        </Container>
      </Box>

      <Box component="section" className="how-it-works-section">
        <Container maxWidth="lg">
          <div className="section-title-wrap" data-scroll-reveal="fade-up">
            <span className="section-pill-tag">A SIMPLE WORKFLOW</span>
            <Typography variant="h2" className="section-main-heading">From invoice to payment record</Typography>
            <Typography variant="body1" className="section-main-sub">
              Keep the everyday billing steps clear and connected.
            </Typography>
          </div>
          <div className="workflow-steps">
            {[
              {
                number: '01',
                title: 'Create an invoice',
                desc: 'Add customer and item details, then prepare a GST invoice.',
                icon: <ReceiptLong sx={{ fontSize: 20 }} />,
                meta: 'HSN/SAC & GST Ready',
                accent: '#9A4F2F',
                tint: '#FAF0EA',
                border: '#EAD3C5',
                preview: (
                  <div className="wf-mini-ui wf-mini-invoice" aria-hidden="true">
                    <div className="wf-mini-row wf-mini-head">
                      <span className="wf-mini-code">INV-2026-0412</span>
                      <span className="wf-mini-chip wf-chip-sage">GST 18%</span>
                    </div>
                    <div className="wf-mini-line">
                      <span>Cloud Hosting Plan</span>
                      <strong>₹42,000</strong>
                    </div>
                    <div className="wf-mini-line wf-mini-muted">
                      <span>CGST + SGST</span>
                      <span>₹7,560</span>
                    </div>
                    <div className="wf-mini-total">
                      <span>Total Due</span>
                      <strong>₹49,560</strong>
                    </div>
                  </div>
                ),
              },
              {
                number: '02',
                title: 'Record the payment',
                desc: 'Choose a supported method and save the payment against the invoice.',
                icon: <Payments sx={{ fontSize: 20 }} />,
                meta: 'UPI, Bank, Card & Cash',
                accent: '#B7791F',
                tint: '#FDF5E7',
                border: '#EEDCB8',
                preview: (
                  <div className="wf-mini-ui wf-mini-payment" aria-hidden="true">
                    <div className="wf-mini-row wf-mini-head">
                      <span className="wf-mini-method">UPI · GPay</span>
                      <span className="wf-mini-chip wf-chip-amber">Paid</span>
                    </div>
                    <div className="wf-mini-amount-row">
                      <span className="wf-mini-check"><CheckCircle sx={{ fontSize: 18 }} /></span>
                      <div>
                        <strong>₹49,560.00</strong>
                        <small>Ref: UTR43298104</small>
                      </div>
                    </div>
                    <div className="wf-mini-total">
                      <span>Invoice Balance</span>
                      <strong className="wf-text-sage">₹0.00</strong>
                    </div>
                  </div>
                ),
              },
              {
                number: '03',
                title: 'Send the invoice',
                desc: 'Email the invoice PDF, with an online payment link when needed.',
                icon: <Email sx={{ fontSize: 20 }} />,
                meta: 'PDF + Online Pay Link',
                accent: '#2D6A4F',
                tint: '#EDF6F0',
                border: '#C9E1D2',
                preview: (
                  <div className="wf-mini-ui wf-mini-email" aria-hidden="true">
                    <div className="wf-mini-row wf-mini-head">
                      <span className="wf-mini-code">To: accounts@client.in</span>
                      <span className="wf-mini-chip wf-chip-sage">Delivered</span>
                    </div>
                    <div className="wf-mini-attachment">
                      <span className="wf-pdf-tag">PDF</span>
                      <div>
                        <strong>INV-2026-0412.pdf</strong>
                        <small>Tax Invoice · 128 KB</small>
                      </div>
                    </div>
                    <div className="wf-mini-total">
                      <span>Payment link included</span>
                      <span className="wf-mini-link-pill">Pay online →</span>
                    </div>
                  </div>
                ),
              },
            ].map((step) => (
              <article
                className="workflow-step-card wf-card-v2"
                style={{
                  '--wf-accent': step.accent,
                  '--wf-tint': step.tint,
                  '--wf-border': step.border,
                }}
                data-scroll-reveal="fade-up"
                key={step.number}
              >
                <div className="wf-card-header">
                  <div className="wf-step-badge-wrap">
                    <span className="wf-step-label">STEP</span>
                    <span className="wf-step-num">{step.number}</span>
                  </div>
                  <div className="wf-card-icon">{step.icon}</div>
                </div>
                {step.preview}
                <div className="wf-card-body">
                  <h3>{step.title}</h3>
                  <p>{step.desc}</p>
                </div>
                <div className="wf-card-footer">
                  <span className="wf-meta-dot" aria-hidden="true" />
                  <span>{step.meta}</span>
                </div>
              </article>
            ))}
          </div>
        </Container>
      </Box>

      {/* 3. Real Tax Invoice Templates Showcase */}
      <Box component="section" id="templates" className="templates-showcase-section">
        <Container maxWidth="lg">
          <div className="section-title-wrap" data-scroll-reveal="fade-up">
            <span className="section-pill-tag">TAX INVOICE TEMPLATES</span>
            <Typography variant="h2" className="section-main-heading">
              Professional GST Invoices for Every Business
            </Typography>
            <Typography variant="body1" className="section-main-sub">
              Preview invoice layouts with GST, HSN/SAC, QR payment, and signature areas. Select a company to view a sample design.
            </Typography>
          </div>

          {/* Template Selector Tabs */}
          <div className="template-tabs-row">
            {INVOICE_TEMPLATES.map((t) => (
              <button
                key={t.id}
                type="button"
                aria-pressed={selectedTemplate === t.id}
                aria-controls="invoice-preview"
                className={`template-tab-btn ${selectedTemplate === t.id ? 'active' : ''}`}
                onClick={() => setSelectedTemplate(t.id)}
              >
                <span className="tab-bullet" />
                <span>{t.company}</span>
              </button>
            ))}
          </div>
        </Container>

        {/* Continuous Moving Invoices Marquee Track */}
        {selectedTemplate ? (() => {
          const activeInv = INVOICE_TEMPLATES.find((inv) => inv.id === selectedTemplate);
          return (
            <Container maxWidth="sm" id="invoice-preview" className="selected-invoice-preview" aria-live="polite">
              <div className="selected-invoice-showcase" style={{ '--inv-primary': activeInv.theme?.primary, '--inv-shade': activeInv.theme?.shade, '--inv-border': activeInv.theme?.border }}>
                <div className="invoice-showcase-art" style={{ '--invoice-image-position': activeInv.bannerPosition || 'center center' }}>
                  <img src={activeInv.banner} alt="" aria-hidden="true" />
                  <span className="invoice-showcase-shade" />
                  <span className="invoice-showcase-label"><ReceiptLong sx={{ fontSize: 16 }} /> {activeInv.docTitle}</span>
                  <span className="invoice-showcase-company">{activeInv.company}</span>
                </div>
                <TaxInvoiceSheet inv={activeInv} isSelected />
              </div>
              <Button onClick={() => setSelectedTemplate(null)} className="hero-secondary-btn">
                Show all invoices
              </Button>
            </Container>
          );
        })() : (
        <div id="invoice-preview" className="invoices-marquee-container" data-scroll-reveal="fade-up-left" data-scroll-duration="1500">
          <div className="invoices-marquee-track">
            {INVOICE_TEMPLATES.concat(INVOICE_TEMPLATES).map((inv, idx) => (
              <div
                key={`${inv.id}-${idx}`}
                className={`invoice-carousel-item is-brand-${inv.id}`}
                style={{ '--inv-primary': inv.theme?.primary, '--inv-secondary': inv.theme?.secondary, '--inv-tint': inv.theme?.tint, '--inv-border': inv.theme?.border, '--inv-shade': inv.theme?.shade }}
              >
                <div className="invoice-showcase-art" style={{ '--invoice-image-position': inv.bannerPosition || 'center center' }}>
                  <img src={inv.banner} alt="" aria-hidden="true" />
                  <span className="invoice-showcase-shade" />
                  <span className="invoice-showcase-label"><ReceiptLong sx={{ fontSize: 16 }} /> {inv.docTitle}</span>
                  <span className="invoice-showcase-company">{inv.company}</span>
                </div>
                <TaxInvoiceSheet
                  inv={inv}
                  isSelected={selectedTemplate === inv.id}
                  onSelect={(id) => setSelectedTemplate(id)}
                />
              </div>
            ))}
          </div>
        </div>
        )}
      </Box>

      <Box component="section" className="landing-feature-ribbon" aria-label="IBMS billing features">
        <Container maxWidth="lg">
          <div className="landing-feature-ribbon-heading" data-scroll-reveal="fade-up">
            <span className="feature-ribbon-spark" aria-hidden="true">✦</span>
            <span>Billing tools for everyday work</span>
          </div>
        </Container>
        <div className="feature-ribbon-viewport" data-scroll-reveal="fade-up-right" data-scroll-duration="1500">
          <div className="feature-ribbon-track">
            {LANDING_FEATURE_CARDS.concat(LANDING_FEATURE_CARDS).map((feature, index) => (
              <article
                className="feature-ribbon-card"
                key={`${feature.title}-${index}`}
                aria-hidden={index >= LANDING_FEATURE_CARDS.length}
                style={{
                  '--feat-accent': feature.accent,
                  '--feat-title': feature.titleColor,
                  '--feat-bg': feature.bg,
                  '--feat-border': feature.border,
                  '--feat-icon-bg': feature.iconBg,
                }}
              >
                <span className="feature-ribbon-art" style={{ '--feature-image-position': feature.imagePosition }}>
                  <img src={feature.image || invoiceWorkspaceImage} alt="" aria-hidden="true" />
                  <span className="feature-ribbon-icon" aria-hidden="true">{feature.icon}</span>
                </span>
                <div className="feature-ribbon-content">
                  <h3>{feature.title}</h3>
                  <p>{feature.description}</p>
                </div>
              </article>
            ))}
          </div>
        </div>
      </Box>

      <Box component="section" className="feature-showcase-intro">
        <Container maxWidth="md">
          <div className="section-title-wrap" data-scroll-reveal="fade-up">
            <span className="section-pill-tag">MADE FOR DAILY BILLING</span>
            <Typography variant="h2" className="section-main-heading">The tools you need, in a clear flow</Typography>
            <Typography variant="body1" className="section-main-sub">
              Move from creating an invoice to recording and sharing it, with the supporting details easy to find.
            </Typography>
          </div>
        </Container>
      </Box>

      {/* 4. Payment recording */}
      <Box component="section" id="payments" className="feature-interactive-section">
        <Container maxWidth="lg">
          <Grid container spacing={6} alignItems="center">
            <Grid item xs={12} md={6} data-scroll-reveal="fade-right" data-scroll-duration="2000">
              <span className="feature-pill-badge">PAYMENT COLLECTION</span>
              <Typography variant="h2" className="feature-section-heading">
                Record payments with the details that matter.
              </Typography>
              <Typography variant="body1" className="feature-section-desc">
                Keep received payments associated with their invoices. IBMS supports recording UPI, card, cash, cheque, bank transfer, and internet banking payments.
              </Typography>

              <div className="feature-points-list">
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 0 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Record payment method, amount, and transaction reference</span>
                </div>
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 1 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Review payment status and related invoice details</span>
                </div>
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 2 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Use UPI, bank transfer, card, cash, cheque, or internet banking</span>
                </div>
              </div>

            </Grid>

            <Grid item xs={12} md={6} data-scroll-reveal="fade-left" data-scroll-duration="2000">
              {/* Interactive Payment UI Card */}
              <div className="interactive-payment-card">
                <div className="payment-card-header">
                  <div className="inv-badge-group">
                    <span className="inv-label">Sample invoice #8942</span>
                    <span className="inv-example-pill">Example</span>
                  </div>
                  <span className="payment-amount-display">₹1,24,500.00</span>
                </div>

                <div className="payment-options-heading">
                  <strong>Choose a payment method</strong>
                  <span>{PAYMENT_MODES.length} supported methods</span>
                </div>
                <div className="payment-methods-selector" role="group" aria-label="Sample payment method">
                  {PAYMENT_MODES.map((mode) => (
                    <button
                      type="button"
                      aria-pressed={selectedPayment === mode.id}
                      key={mode.id}
                      className={`payment-option-pill ${selectedPayment === mode.id ? 'selected' : ''}`}
                      onClick={() => setSelectedPayment(mode.id)}
                    >
                      <div className={`option-icon-box ${mode.color}`}>{PAYMENT_ICONS[mode.id]}</div>
                      <span className="option-name">{mode.name}</span>
                      {selectedPayment === mode.id && <Check className="selected-check" />}
                    </button>
                  ))}
                </div>

                <div className="payment-status-footer">
                  <span className="status-live-dot" />
                  <span>Example payment options — record the received payment in IBMS</span>
                </div>
              </div>
            </Grid>
          </Grid>
        </Container>
      </Box>

      {/* 5. Email invoice sharing */}
      <Box component="section" id="share" className="feature-interactive-section alt-bg">
        <Container maxWidth="lg">
          <Grid container spacing={6} alignItems="center">
            <Grid item xs={12} md={6} data-scroll-reveal="fade-right" data-scroll-duration="2000">
              <div className="invoice-email-visual">
                <span className="email-float-chip" aria-hidden="true"><Check /> PDF ready</span>
                <div className="invoice-email-preview">
                  <div className="email-preview-header">
                    <span className="email-preview-icon">{CHANNEL_ICONS.email}</span>
                    <div><strong>Invoice email</strong><span>PDF attachment</span></div>
                    <span className="email-status-pill"><Check /> Ready</span>
                  </div>
                  <div className="email-preview-divider" />
                  <div className="email-preview-line"><span>To</span><strong>Customer email address</strong></div>
                  <div className="email-preview-document">
                    <span className="email-document-thumb" aria-hidden="true">
                      <span className="email-document-icon">PDF</span>
                      <span className="email-document-lines"><i /><i /><i /></span>
                    </span>
                    <div><strong>Invoice document</strong><span>Generated from the invoice record</span></div>
                    <CheckCircle className="email-document-check" />
                  </div>
                  <div className="email-preview-note">
                    <CheckCircle />
                    <span>Option to include an online payment link</span>
                  </div>
                </div>
              </div>
            </Grid>

            <Grid item xs={12} md={6} data-scroll-reveal="fade-left" data-scroll-duration="2000">
              <span className="feature-pill-badge">INVOICE EMAIL</span>
              <Typography variant="h2" className="feature-section-heading">
                Send the invoice PDF to your customer.
              </Typography>
              <Typography variant="body1" className="feature-section-desc">
                Send an issued invoice to the customer’s email address with its generated PDF attached. Include an online payment button when it’s useful.
              </Typography>

              <div className="feature-points-list">
                <div className="point-item">
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Send from the invoice details view</span>
                </div>
                <div className="point-item">
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Attach the generated invoice PDF</span>
                </div>
                <div className="point-item">
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Optionally include an online payment link</span>
                </div>
              </div>

            </Grid>
          </Grid>
        </Container>
      </Box>

      {/* 6. Invoice and payment records */}
      <Box component="section" id="inventory" className="feature-interactive-section">
        <Container maxWidth="lg">
          <Grid container spacing={6} alignItems="center">
            <Grid item xs={12} md={6} data-scroll-reveal="fade-right" data-scroll-duration="2000">
              <span className="feature-pill-badge">RECORD MANAGEMENT</span>
              <Typography variant="h2" className="feature-section-heading">
                Find invoice and payment details in one workspace.
              </Typography>
              <Typography variant="body1" className="feature-section-desc">
                Use the dashboard and dedicated lists to review invoice and payment records, check their statuses, and open the details you need.
              </Typography>

              <div className="feature-points-list">
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 0 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>See invoice and payment summaries on the dashboard</span>
                </div>
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 1 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Open individual records to review their details</span>
                </div>
                <div className="point-item" data-scroll-reveal style={{ '--reveal-order': 2 }}>
                  <CheckCircle sx={{ color: '#236C39', fontSize: 20 }} />
                  <span>Search invoice and payment records from the dashboard</span>
                </div>
              </div>

            </Grid>

            <Grid item xs={12} md={6} data-scroll-reveal="fade-left" data-scroll-duration="2000">
              <div className="records-overview-visual">
                <span className="workspace-float-chip" aria-hidden="true"><AccountBalanceWallet /> One workspace</span>
                <div className="records-overview-card">
                  <div className="records-overview-header">
                    <div><span className="records-overview-eyebrow">WORKSPACE</span><strong>Business records</strong></div>
                    <span className="records-overview-header-icon"><AccountBalanceWallet /></span>
                  </div>
                  <div className="records-overview-toolbar">
                    <span className="records-toolbar-dot" />
                    <span className="records-toolbar-dot" />
                    <span className="records-toolbar-dot" />
                    <span className="records-toolbar-label">INVOICES &amp; PAYMENTS</span>
                  </div>
                  <div className="records-overview-row">
                    <span className="records-overview-icon"><ReceiptLong /></span>
                    <div><strong>Invoices</strong><span>View invoice details and status</span></div>
                    <span className="records-overview-action"><span>View</span><ArrowForward /></span>
                  </div>
                  <div className="records-overview-row">
                    <span className="records-overview-icon payment"><Payments /></span>
                    <div><strong>Payments</strong><span>Review recorded payments and status</span></div>
                    <span className="records-overview-action"><span>View</span><ArrowForward /></span>
                  </div>
                  <div className="records-overview-footer">
                    <CheckCircle />
                    <span>Invoice and payment records are available in their respective modules.</span>
                  </div>
                </div>
              </div>
            </Grid>
          </Grid>
        </Container>
      </Box>

      {/* 7. Benefits */}
      <Box component="section" className="landing-benefits-section">
        <Container maxWidth="lg">
          <div className="section-title-wrap" data-scroll-reveal="fade-up">
            <span className="section-pill-tag">BUILT FOR EVERYDAY BILLING</span>
            <Typography variant="h2" className="section-main-heading">A clearer way to manage the details</Typography>
          </div>
          <div className="landing-benefit-grid">
            {[
              [ReceiptLong, 'Invoice information, organized', 'Create, view, and manage invoices with customer, item, and GST details.'],
              [Payments, 'Payment records you can review', 'Record supported payment methods and keep payment details accessible.'],
              [Email, 'Documents ready to share', 'Generate invoice PDFs and send them to customers by email.'],
            ].map(([Icon, title, description], index) => (
              <article className="landing-benefit-card" data-scroll-reveal="fade-up" key={title}>
                <div className="benefit-card-topline">
                  <span className="benefit-card-mark"><Icon /></span>
                  <span className="benefit-card-index">0{index + 1}</span>
                </div>
                <div className="benefit-card-copy">
                  <h3>{title}</h3>
                  <p>{description}</p>
                </div>
                <span className="benefit-card-accent" aria-hidden="true" />
              </article>
            ))}
          </div>
        </Container>
      </Box>

      {/* 8. Final CTA Banner */}
      <Box component="section" className="swipe-cta-banner">
        <Container maxWidth="md">
          <div className="swipe-cta-card">
            <div className="cta-top-spark" data-scroll-reveal="fade-up">
              <span>INVOICE AND PAYMENT MANAGEMENT</span>
            </div>
            <Typography variant="h2" className="cta-bold-title" data-scroll-reveal="fade-up">
              Ready to Simplify Your Invoicing &amp; Payments?
            </Typography>
            <Typography variant="body1" className="cta-bold-sub" data-scroll-reveal="fade-up">
              Create GST invoices, record payments, and email customer-ready invoice PDFs.
            </Typography>
            <Button href="/register" variant="contained" className="cta-action-btn" data-scroll-reveal="fade-up">Create Account</Button>
          </div>
        </Container>
      </Box>

      {/* 9. Footer */}
      <Box component="footer" className="swipe-footer">
        <Container maxWidth="lg">
          <div className="footer-top-row">
            <Box className="footer-brand">
              <InvoiceBillingLogo size={18} />
              <BrandName />
            </Box>
            <div className="footer-link-groups">
              <nav className="footer-link-group" aria-label="Product links">
                <span className="footer-link-heading">Explore</span>
                <div className="footer-nav-links">
                  <a href="#templates">Invoices</a>
                  <a href="#payments">Payments</a>
                  <a href="#share">Email invoices</a>
                  <a href="#inventory">Records</a>
                </div>
              </nav>
              <nav className="footer-link-group" aria-label="Legal links">
                <span className="footer-link-heading">Legal</span>
                <div className="footer-nav-links">
                  <a href="/privacy">Privacy Policy</a>
                  <a href="/terms">Terms of Service</a>
                </div>
              </nav>
            </div>
          </div>
          <div className="footer-bottom-row">
            <Typography variant="body2" className="footer-copyright">
              &copy; 2026 IBMS Platform.
            </Typography>
            <span className="footer-badge">Billing and invoicing for Indian businesses</span>
          </div>
        </Container>
      </Box>
    </Box>
  );
};

export default Landing;
