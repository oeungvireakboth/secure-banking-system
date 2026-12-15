
using secureBankingSystem.Services;
using Xunit;

namespace SecureBankingSystem.Tests
{
    public class PasswordValidatorTests
    {
        [Theory]
        [InlineData("hello123")]
        [InlineData("HelloWorld123")]
        [InlineData("helloworld123!")]
        [InlineData("HELLOWORLD123!")]
        [InlineData("HelloWorld!!!")]
        [InlineData("")]
        [InlineData("            ")]
        public void IsValid_InvalidPassword_ReturnsFalse(string password)
        {
            Assert.False(PasswordValidator.IsValid(password));
        }

        [Theory]
        [InlineData("HelloWorld123!")]
        [InlineData("SecureBank2026@")]
        public void IsValid_ValidPassword_ReturnsTrue(string password)
        {
            Assert.True(PasswordValidator.IsValid(password));
        }
    }
}
