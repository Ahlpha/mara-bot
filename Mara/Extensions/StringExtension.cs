namespace MG13.Extensions
{
    public static class StringExtension
    {
        public static string GetFilenameFromClass(this string? value)
        {
            var parts = value?.Split("\\");
            if (parts?.Length > 0)
            {
                return parts.Last();
            }
            else
            {
                return value ?? "";
            }
        }
    }
}
