namespace EvoV.Phone
{
    /// <summary>
    /// Maze Bank transaction ledger recording split out of <see cref="PhoneState"/> by responsibility.
    /// </summary>
    public sealed partial class PhoneState
    {
        public void RecordTransaction(string title, int delta, bool isBankAccount, string timestampText)
        {
            if (delta == 0 || !isBankAccount)
            {
                return;
            }

            var entry = new BankTransactionEntry
            {
                Id = _nextTransactionId++,
                Title = string.IsNullOrWhiteSpace(title) ? (delta > 0 ? "Setoran Bank" : "Debit Bank") : title.Trim(),
                Delta = delta,
                IsBankAccount = true,
                TimestampText = string.IsNullOrWhiteSpace(timestampText) ? "--:--" : timestampText.Trim()
            };

            _transactions.Insert(0, entry);
            while (_transactions.Count > MaxTransactions)
            {
                _transactions.RemoveAt(_transactions.Count - 1);
            }
        }
    }
}
