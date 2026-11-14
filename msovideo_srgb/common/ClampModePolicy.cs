namespace msovideo_srgb
{
    public static class ClampModePolicy
    {
        public static bool ApplySdr(bool hdrActive, bool requested, bool available) => !hdrActive && requested && available;
    }
}
