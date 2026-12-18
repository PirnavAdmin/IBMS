namespace Billing.Domain.Entities;

public class SubscriptionReminderSetting
{
    public int Id { get; set; }

    public int TenantId { get; set; } = 1;
    public Tenant? Tenant { get; set; }

    public bool RemindersEnabled { get; set; } = true;

    /// <summary>
    /// Comma-separated list of days before expiry when reminders trigger (e.g., "3,2,1" or "7,5,3,1").
    /// </summary>
    public string ReminderDaysCsv { get; set; } = "3,2,1";

    public bool EmailDeliveryEnabled { get; set; } = true;

    public bool WebhookDeliveryEnabled { get; set; } = true;

    public string? ContactEmail { get; set; }

    public string? ContactPhone { get; set; }

    public string? RenewalInstructions { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }

    public List<int> GetReminderDays()
    {
        if (string.IsNullOrWhiteSpace(ReminderDaysCsv))
            return new List<int> { 3, 2, 1 };

        var parsed = ReminderDaysCsv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var d) ? d : -1)
            .Where(d => d > 0 && d <= 365)
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        return parsed.Count > 0 ? parsed : new List<int> { 3, 2, 1 };
    }
}
