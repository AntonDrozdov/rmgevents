using System.Text;
using System.Text.RegularExpressions;

namespace Infrastructure.Services;

public static class InvitationFileName
{
    public static string Create(string eventName, string guestName)
    {
        static string Clean(string value, string fallback)
        {
            var clean = Regex.Replace(value.Normalize(NormalizationForm.FormC), @"[^\p{L}\p{Nd}]+", "_").Trim('_');
            return clean.Length == 0 ? fallback : clean;
        }

        return $"{Clean(eventName, "Мероприятие")}_{Clean(guestName, "Гость")}.pdf";
    }
}
