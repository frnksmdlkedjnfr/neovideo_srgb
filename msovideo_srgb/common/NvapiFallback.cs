using System;

namespace msovideo_srgb
{
    public static class NvapiFallback
    {
        public static bool Apply(Action primary, Action clearPrimary, Action fallback)
        {
            try { primary(); return false; }
            catch (ExternalAPIException e) when (e.ErrorCode == -104)
            {
                // A failed cleanup must stop here to avoid stacking two calibrations.
                clearPrimary();
                fallback();
                return true;
            }
        }
    }
}
