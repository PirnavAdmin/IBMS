import React from 'react';
import { BrandName } from '../../components/BrandName';
import Typography from '@mui/material/Typography';
import Check from '@mui/icons-material/Check';
import ReceiptLong from '@mui/icons-material/ReceiptLong';
import Email from '@mui/icons-material/Email';
import SyncAlt from '@mui/icons-material/SyncAlt';

export const HeroMockup = () => (
  <div className="hero-mockup-wrapper">
    <div className="hero-features-card">
      <div className="features-card-topline">
        <BrandName />
        <span className="features-card-label">BUSINESS SUITE</span>
      </div>

      <div className="features-card-intro">
        <span className="features-eyebrow">BILLING, MADE SIMPLE</span>
        <h2>More time for your business.</h2>
        <p>Everyday billing tools, working together in one place.</p>
      </div>

      <div className="hero-feature-list">
        <div className="hero-feature-row">
          <span className="hero-feature-icon"><ReceiptLong /></span>
          <div>
            <strong>GST-ready invoices</strong>
            <span>Capture customer, item, and tax details</span>
          </div>
        </div>
        <div className="hero-feature-row">
          <span className="hero-feature-icon"><Check /></span>
          <div>
            <strong>Payment records</strong>
            <span>Keep received payments linked to invoices</span>
          </div>
        </div>
        <div className="hero-feature-row">
          <span className="hero-feature-icon"><Email /></span>
          <div>
            <strong>Email invoice PDFs</strong>
            <span>Include an online payment link if needed</span>
          </div>
        </div>
      </div>

      <div className="features-card-footer">
        <SyncAlt />
        <span>Review invoices and payments in IBMS</span>
      </div>
    </div>

    {/* Phone Mockup */}
    <div className="hero-phone-mockup">
      <div className="phone-screen">
        <div className="phone-check-circle">
          <Check sx={{ fontSize: 22, color: '#ffffff' }} />
        </div>
        <Typography variant="subtitle2" className="phone-success-title">
          Payment recorded
        </Typography>
        <Typography variant="h5" className="phone-success-amount">
          ₹19,498.00
        </Typography>
        <div className="phone-payment-method">
          <span>Recorded via UPI</span>
        </div>
      </div>
    </div>
  </div>
);

export default HeroMockup;
