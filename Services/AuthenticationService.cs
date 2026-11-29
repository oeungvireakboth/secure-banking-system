
using System.Collections.Generic;
using secureBankingSystem.Models;
using secureBankingSystem.Data;

namespace secureBankingSystem.Services
{
    public class AuthenticationService
    {
        private readonly List<User> users;
        private readonly DatabaseService database;
        private readonly PasswordService passwordService = new PasswordService();

        private const int MaxFailedAttempts = 3;
        private static readonly TimeSpan LockoutDuration =
            TimeSpan.FromMinutes(15);

        public AuthenticationService(
            List<User> users,
            DatabaseService database)
        {
            this.users = users;
            this.database = database;
        }

        public User? Login(string username, string password)
        {
            foreach (User user in users)
            {
                if (user.Username != username)
                    continue;

                // Check whether the account is locked.
                if (database.IsAccountLocked(username))
                    return null;

                // Record an incorrect password.
                if (!passwordService.VerifyPassword(
                    password, user.PasswordHash))
                {
                    database.RecordFailedLogin(
                        username,
                        MaxFailedAttempts,
                        LockoutDuration);

                    return null;
                }

                // Upgrade older password hashes after successful login.
                if (passwordService.NeedsRehash(user.PasswordHash))
                {
                    string newPasswordHash =
                        passwordService.HashPassword(password);

                    database.UpdatePasswordHash(
                        user.Username,
                        newPasswordHash);

                    user.PasswordHash = newPasswordHash;
                }

                // Clear failed attempts after successful authentication.
                database.ResetLoginAttempts(username);

                return user;
            }

            return null;
        }
    }
}
