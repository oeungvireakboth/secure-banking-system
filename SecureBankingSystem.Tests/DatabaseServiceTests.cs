using Microsoft.Data.Sqlite;
using secureBankingSystem.Data;
using Xunit;

namespace SecureBankingSystem.Tests
{
    public class DatabaseServiceTests
    {
        [Fact]
        public void UpdateBalanceAndSaveTransaction_UpdatesBalanceAndHistory()
        {
            string dbPath = Path.Combine(
                Path.GetTempPath(),
                $"banking_test_{Guid.NewGuid()}.db");

            try
            {
                var database = new DatabaseService(
                $"Data Source={dbPath};Pooling=False");

                database.InitializeDatabase();

                // Create a test account with $100
                database.SaveUser(
                    "TestUser",
                    "test@example.com",
                    25,
                    "1234567890",
                    "test-hash",
                    100m);

                // Deposit $50
                database.UpdateBalanceAndSaveTransaction(
                    "TestUser",
                    150m,
                    "Deposited $50");

                // Verify the updated balance
                var users = database.LoadUsers();

                Assert.Single(users);
                Assert.Equal(150m, users[0].Balance);

                // Verify the transaction history
                var transactions = database.LoadTransactions("TestUser");

                Assert.Single(transactions);
                Assert.Equal("Deposited $50", transactions[0]);
            }
            finally
            {
                if (File.Exists(dbPath))
                {
                    File.Delete(dbPath);
                }
            }
        }

        [Fact]
        public void UpdateBalanceAndSaveTransaction_RollsBackWhenTransactionInsertFails()
        {
            string dbPath = Path.Combine(
                Path.GetTempPath(),
                $"banking_rollback_{Guid.NewGuid()}.db");

            try
            {
                var database = new DatabaseService(
                    $"Data Source={dbPath};Pooling=False");

                database.InitializeDatabase();

                database.SaveUser(
                    "RollbackUser",
                    "rollback@example.com",
                    25,
                    "1234567890",
                    "test-hash",
                    100m);

                // Create a trigger that deliberately makes transaction insertion fail
                using (var connection = new SqliteConnection(
                    $"Data Source={dbPath};Pooling=False"))
                {
                    connection.Open();

                    using var command = connection.CreateCommand();

                    command.CommandText = @"
                CREATE TRIGGER FailTransactionInsert
                BEFORE INSERT ON Transactions
                BEGIN
                    SELECT RAISE(ABORT, 'Simulated database failure');
                END;
            ";

                    command.ExecuteNonQuery();
                }

                // The database operation should fail
                Assert.Throws<SqliteException>(() =>
                    database.UpdateBalanceAndSaveTransaction(
                        "RollbackUser",
                        150m,
                        "Deposited $50"));

                // Verify the original balance remains unchanged
                var users = database.LoadUsers();

                Assert.Equal(100m, users[0].Balance);

                // Verify no transaction was recorded
                var transactions = database.LoadTransactions("RollbackUser");

                Assert.Empty(transactions);
            }
            finally
            {
                if (File.Exists(dbPath))
                {
                    File.Delete(dbPath);
                }
            }
        }

        [Fact]
        public void RecordFailedLogin_ExpiredLockout_ResetsFailedAttempts()
        {
            string databasePath = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid() + ".db");

            try
            {
                string connectionString =
                    $"Data Source={databasePath};Pooling=False";

                var database = new DatabaseService(connectionString);
                database.InitializeDatabase();

                // Three failed attempts trigger a lockout.
                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                Assert.True(database.IsAccountLocked("testuser"));

                // Simulate the lockout expiring.
                using (var connection = new SqliteConnection(connectionString))
                {
                    connection.Open();

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
                UPDATE LoginAttempts
                SET LockoutUntil = $expired
                WHERE Username = $username;
            ";

                    command.Parameters.AddWithValue(
                        "$expired",
                        DateTime.UtcNow.AddMinutes(-1).ToString("O"));

                    command.Parameters.AddWithValue("$username", "testuser");

                    command.ExecuteNonQuery();
                }

                Assert.False(database.IsAccountLocked("testuser"));

                // The next failed attempt should start a fresh count.
                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                Assert.False(database.IsAccountLocked("testuser"));

                // Two more failures should trigger a new lockout.
                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                Assert.False(database.IsAccountLocked("testuser"));

                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                Assert.True(database.IsAccountLocked("testuser"));
            }
            finally
            {
                if (File.Exists(databasePath))
                    File.Delete(databasePath);
            }
        }

        [Fact]
        public void RecordFailedLogin_AlreadyLocked_DoesNotExtendLockout()
        {
            string databasePath = Path.Combine(
                Path.GetTempPath(),
                Guid.NewGuid() + ".db");

            try
            {
                string connectionString =
                    $"Data Source={databasePath};Pooling=False";

                var database = new DatabaseService(connectionString);
                database.InitializeDatabase();

                // Trigger the lockout.
                for (int i = 0; i < 3; i++)
                {
                    database.RecordFailedLogin(
                        "testuser", 3, TimeSpan.FromMinutes(15));
                }

                DateTime originalLockout;

                // Read the original lockout expiry.
                using (var connection = new SqliteConnection(connectionString))
                {
                    connection.Open();

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
                SELECT LockoutUntil
                FROM LoginAttempts
                WHERE Username = $username;
            ";

                    command.Parameters.AddWithValue("$username", "testuser");

                    originalLockout = DateTime.Parse(
                        (string)command.ExecuteScalar()!,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind);
                }

                // Another failed attempt must not extend the lockout.
                database.RecordFailedLogin(
                    "testuser", 3, TimeSpan.FromMinutes(15));

                DateTime updatedLockout;

                using (var connection = new SqliteConnection(connectionString))
                {
                    connection.Open();

                    using var command = connection.CreateCommand();
                    command.CommandText = @"
                SELECT LockoutUntil
                FROM LoginAttempts
                WHERE Username = $username;
            ";

                    command.Parameters.AddWithValue("$username", "testuser");

                    updatedLockout = DateTime.Parse(
                        (string)command.ExecuteScalar()!,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.RoundtripKind);
                }

                Assert.Equal(originalLockout, updatedLockout);
            }
            finally
            {
                if (File.Exists(databasePath))
                    File.Delete(databasePath);
            }
        }

    }
}
