using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using System.Globalization;


namespace secureBankingSystem.Data
{
    public class DatabaseService
    {
        private readonly string connectionString;

        public DatabaseService(string connectionString)
        {
            this.connectionString = connectionString;
        }

        public void InitializeDatabase()
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
                CREATE TABLE IF NOT EXISTS Users (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Username TEXT NOT NULL UNIQUE,
                    Email TEXT NOT NULL,
                    Age INTEGER NOT NULL,
                    Phone TEXT NOT NULL,
                    PasswordHash TEXT NOT NULL,
                    Balance TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Transactions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Username TEXT NOT NULL,
                    Description TEXT NOT NULL,
                    CreatedAt TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS LoginAttempts (
                Username TEXT PRIMARY KEY,
                FailedAttempts INTEGER NOT NULL DEFAULT 0,
                LockoutUntil TEXT NULL
                );
            ";
            command.ExecuteNonQuery();
        }

        public void SaveUser(
            string username,
            string email,
            int age,
            string phone,
            string passwordHash,
            decimal balance)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            INSERT INTO Users
            (Username, Email, Age, Phone, PasswordHash, Balance)
            VALUES
            ($username, $email, $age, $phone, $passwordHash, $balance);
            ";

            command.Parameters.AddWithValue("$username", username);
            command.Parameters.AddWithValue("$email", email);
            command.Parameters.AddWithValue("$age", age);
            command.Parameters.AddWithValue("$phone", phone);
            command.Parameters.AddWithValue("$passwordHash", passwordHash);
            command.Parameters.AddWithValue(
            "$balance",
            balance.ToString(System.Globalization.CultureInfo.InvariantCulture));

            command.ExecuteNonQuery();
        }

        public void UpdateUserBalance(string username, decimal balance)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            UPDATE Users
            SET Balance = $balance
            WHERE Username = $username;
            ";

            command.Parameters.AddWithValue(
            "$balance",
            balance.ToString(System.Globalization.CultureInfo.InvariantCulture));

            command.Parameters.AddWithValue("$username", username);

            command.ExecuteNonQuery();
        }

        public void UpdatePasswordHash(string username, string newPasswordHash)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            UPDATE Users
            SET PasswordHash = $passwordHash
            WHERE Username = $username;
            ";

            command.Parameters.AddWithValue("$passwordHash", newPasswordHash);
            command.Parameters.AddWithValue("$username", username);

            int rowsUpdated = command.ExecuteNonQuery();

            if (rowsUpdated != 1)
            {
                throw new InvalidOperationException(
                    "Password hash could not be updated.");
            }
        }
        public bool IsAccountLocked(string username)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            SELECT LockoutUntil
            FROM LoginAttempts
            WHERE Username = $username;
            ";

            command.Parameters.AddWithValue("$username", username);

            object? result = command.ExecuteScalar();

            if (result == null || result == DBNull.Value)
                return false;

            if (!DateTime.TryParse(
                Convert.ToString(result),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTime lockoutUntil))
            {
                throw new InvalidOperationException(
                    "Stored account lockout time is invalid.");
            }

            return lockoutUntil > DateTime.UtcNow;
        }

        public void RecordFailedLogin(
            string username,
            int maxAttempts,
            TimeSpan lockoutDuration)
        {
            if (maxAttempts < 1 || lockoutDuration <= TimeSpan.Zero)
                throw new ArgumentException("Invalid lockout settings.");

            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var transaction = connection.BeginTransaction();

            int failedAttempts = 0;
            DateTime? existingLockoutUntil = null;

            using (var selectCommand = connection.CreateCommand())
            {
                selectCommand.Transaction = transaction;

                selectCommand.CommandText = @"
                SELECT FailedAttempts, LockoutUntil
                FROM LoginAttempts
                WHERE Username = $username;
                ";

                selectCommand.Parameters.AddWithValue("$username", username);

                using var reader = selectCommand.ExecuteReader();

                if (reader.Read())
                {
                    failedAttempts = reader.GetInt32(0);

                    if (!reader.IsDBNull(1))
                    {
                        if (!DateTime.TryParse(
                            reader.GetString(1),
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind,
                            out DateTime parsedDate))
                        {
                            throw new InvalidOperationException(
                                "Stored account lockout time is invalid.");
                        }

                        existingLockoutUntil = parsedDate;
                    }
                }
            }

            DateTime now = DateTime.UtcNow;

            // Do not extend an existing active lockout.
            if (existingLockoutUntil > now)
            {
                transaction.Commit();
                return;
            }

            // Start a fresh count after an expired lockout.
            if (existingLockoutUntil.HasValue)
                failedAttempts = 0;

            failedAttempts++;

            string? newLockoutUntil = failedAttempts >= maxAttempts
                ? now.Add(lockoutDuration).ToString("O")
                : null;

            using var upsertCommand = connection.CreateCommand();
            upsertCommand.Transaction = transaction;

            upsertCommand.CommandText = @"
            INSERT INTO LoginAttempts
            (Username, FailedAttempts, LockoutUntil)
            VALUES
            ($username, $failedAttempts, $lockoutUntil)
            ON CONFLICT(Username) DO UPDATE SET
            FailedAttempts = $failedAttempts,
            LockoutUntil = $lockoutUntil;
    ";

            upsertCommand.Parameters.AddWithValue("$username", username);
            upsertCommand.Parameters.AddWithValue(
                "$failedAttempts", failedAttempts);

            upsertCommand.Parameters.AddWithValue(
                "$lockoutUntil",
                newLockoutUntil == null ? DBNull.Value : newLockoutUntil);

            upsertCommand.ExecuteNonQuery();

            transaction.Commit();
        }

        public void ResetLoginAttempts(string username)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
        DELETE FROM LoginAttempts
        WHERE Username = $username;
    ";

            command.Parameters.AddWithValue("$username", username);

            command.ExecuteNonQuery();
        }

        public void SaveTransaction(string username, string description)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            INSERT INTO Transactions (Username, Description, CreatedAt)
            VALUES ($username, $description, $createdAt);
            ";

            command.Parameters.AddWithValue("$username", username);
            command.Parameters.AddWithValue("$description", description);
            command.Parameters.AddWithValue(
            "$createdAt",
            DateTime.UtcNow.ToString("O"));

            command.ExecuteNonQuery();
        }

        public List<string> LoadTransactions(string username)
        {
            var transactions = new List<string>();

            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
                SELECT Description
                FROM Transactions
                WHERE Username = $username
                ORDER BY Id;
            ";

            command.Parameters.AddWithValue("$username", username);

            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                transactions.Add(reader.GetString(0));
            }

            return transactions;
        }

        public List<secureBankingSystem.Models.User> LoadUsers()
        {
            var users = new List<secureBankingSystem.Models.User>();

            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var command = connection.CreateCommand();

            command.CommandText = @"
            SELECT Username, Email, Age, Phone, PasswordHash, Balance
            FROM Users;
            ";

            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                var user = new secureBankingSystem.Models.User(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetInt32(2),
                    reader.GetString(3),
                    reader.GetString(4)
                );

                user.Balance = decimal.Parse(
                    reader.GetString(5),
                    System.Globalization.CultureInfo.InvariantCulture
                );

                users.Add(user);
            }

            return users;
        }

        public void UpdateBalanceAndSaveTransaction(
            string username,
            decimal newBalance,
            string description)
        {
            using var connection = new SqliteConnection(connectionString);
            connection.Open();

            using var transaction = connection.BeginTransaction();

            using var balanceCommand = connection.CreateCommand();

            balanceCommand.Transaction = transaction;

            balanceCommand.CommandText = @"
        UPDATE Users
        SET Balance = $balance
        WHERE Username = $username;
    ";

            balanceCommand.Parameters.AddWithValue(
                "$balance",
                newBalance.ToString(
                    System.Globalization.CultureInfo.InvariantCulture));

            balanceCommand.Parameters.AddWithValue("$username", username);

            int rowsUpdated = balanceCommand.ExecuteNonQuery();

            if (rowsUpdated != 1)
            {
                throw new InvalidOperationException(
                    "Account balance could not be updated.");
            }

            using var transactionCommand = connection.CreateCommand();

            transactionCommand.Transaction = transaction;

            transactionCommand.CommandText = @"
            INSERT INTO Transactions (Username, Description, CreatedAt)
            VALUES ($username, $description, $createdAt);
            ";

            transactionCommand.Parameters.AddWithValue("$username", username);
            transactionCommand.Parameters.AddWithValue("$description", description);
            transactionCommand.Parameters.AddWithValue(
                "$createdAt",
                DateTime.UtcNow.ToString("O"));

            transactionCommand.ExecuteNonQuery();

            transaction.Commit();
        }

    }
}
