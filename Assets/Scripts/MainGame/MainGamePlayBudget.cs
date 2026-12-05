namespace GameDevTV.RTS.MainGame
{
    /// <summary>
    /// Plays you can make while the clock is paused (item 15, approved 2026-12-02).
    /// The third play costs one colony day: the clock runs that day, pauses again, and the budget refills.
    /// </summary>
    public sealed class MainGamePlayBudget
    {
        public const int Max = 3;

        public int Left { get; private set; } = Max;

        /// <summary>Spend one play. True when this play emptied the budget.</summary>
        public bool Spend()
        {
            if (Left > 0) Left--;
            return Left <= 0;
        }

        public void Refill() => Left = Max;

        /// <summary>Save load (PK item 16).</summary>
        internal void RestoreFromSave(int left) => Left = left < 0 ? 0 : (left > Max ? Max : left);

        public bool IsFull => Left >= Max;
    }
}
