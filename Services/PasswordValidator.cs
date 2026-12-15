
namespace secureBankingSystem.Services
{
    public static class PasswordValidator
    {
        public static bool IsValid(string password)
        {
            return !string.IsNullOrWhiteSpace(password) &&
                   password.Length >= 12 &&
                   password.Any(char.IsUpper) &&
                   password.Any(char.IsLower) &&
                   password.Any(char.IsDigit) &&
                   password.Any(c => !char.IsLetterOrDigit(c));
        }
    }
}
