namespace ATOGRegistration.DynamicDashboard.Contracts
{
    public sealed class DynamicFactRow : IFactRow
    {
        // Dimension slots (up to 24 string/categorical dimensions)
        public string? D0 { get; set; }
        public string? D1 { get; set; }
        public string? D2 { get; set; }
        public string? D3 { get; set; }
        public string? D4 { get; set; }
        public string? D5 { get; set; }
        public string? D6 { get; set; }
        public string? D7 { get; set; }
        public string? D8 { get; set; }
        public string? D9 { get; set; }
        public string? D10 { get; set; }
        public string? D11 { get; set; }
        public string? D12 { get; set; }
        public string? D13 { get; set; }
        public string? D14 { get; set; }
        public string? D15 { get; set; }
        public string? D16 { get; set; }
        public string? D17 { get; set; }
        public string? D18 { get; set; }
        public string? D19 { get; set; }
        public string? D20 { get; set; }
        public string? D21 { get; set; }
        public string? D22 { get; set; }
        public string? D23 { get; set; }

        // Numeric metric slots (up to 12 decimal metrics)
        public decimal M0 { get; set; }
        public decimal M1 { get; set; }
        public decimal M2 { get; set; }
        public decimal M3 { get; set; }
        public decimal M4 { get; set; }
        public decimal M5 { get; set; }
        public decimal M6 { get; set; }
        public decimal M7 { get; set; }
        public decimal M8 { get; set; }
        public decimal M9 { get; set; }
        public decimal M10 { get; set; }
        public decimal M11 { get; set; }

        // Date/timestamp slots (up to 4 date fields)
        public DateTime? DT0 { get; set; }
        public DateTime? DT1 { get; set; }
        public DateTime? DT2 { get; set; }
        public DateTime? DT3 { get; set; }
    }
}