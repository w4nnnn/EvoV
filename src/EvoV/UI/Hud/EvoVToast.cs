using GTA;

namespace EvoV.UI
{
    /// <summary>
    /// Centralized entry point for EvoV HUD toast notifications. Replaces scattered
    /// <c>GTA.UI.Notification.PostTicker</c> calls so all notifications render in the
    /// Borderless Sharp Shard toast stack at top-right (below BANK | TUNAI).
    /// </summary>
    public static class EvoVToast
    {
        public static readonly EvoVToastFeed Feed = new EvoVToastFeed();

        public static void Post(string message, bool isImportant = false)
        {
            Feed.Post(message, isImportant, Game.GameTime);
        }

        public static void Post(string message, EvoVToastTone tone, bool isImportant = false)
        {
            Feed.Post(message, tone, isImportant, Game.GameTime);
        }

        public static void PostStructured(
            string title,
            string body,
            string badge,
            EvoVToastTone tone,
            bool isImportant = false)
        {
            Feed.PostStructured(title, body, badge, tone, isImportant, Game.GameTime);
        }

        public static void Clear()
        {
            Feed.Clear();
        }
    }
}
