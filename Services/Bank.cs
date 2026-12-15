using System;
using System.Collections.Generic;
using secureBankingSystem.Models;
using System.Globalization;
using secureBankingSystem.Data;
using Microsoft.Data.Sqlite;

namespace secureBankingSystem.Services
{
    public class Bank
    {

        private List<User> users;
        private AuthenticationService authenticationService;
        private readonly DatabaseService database;

        // Constructor sets up the system and adds a dummy user for testing
        public Bank(DatabaseService database)
        {
            this.database = database;
            users = database.LoadUsers();
            authenticationService = new AuthenticationService(users, database);
        }
        // Returns the logged-in user if credentials match; otherwise returns null

        // Returns true if the amount is valid (greater than zero); otherwise returns false
        public bool IsValidAmount(decimal amount)
        {
            return amount > 0;
        }

        // Allows the logged-in user to deposit money into their balance
        public void Deposit(User user)
        {
            Console.Write("\nEnter amount to deposit: ");
            string input = Console.ReadLine() ?? "";
            decimal amount;

            while (!decimal.TryParse(input, out amount))
            {
                Console.WriteLine("Only numerical data can be entered for deposit.");
                Console.Write("Enter amount to deposit: ");
                input = Console.ReadLine() ?? "";
            }

            if (!AmountValidator.IsValidAmount(amount))
            {
                Console.WriteLine("Deposit amount must be greater than zero.");
                return;
            }


            if (!BalanceCalculator.TryCalculateDeposit(
                user.Balance, amount, out decimal newBalance
                ))
            {
                Console.WriteLine("Unable to process deposit. Please check the amount and try again.");
                return;
            }

            string description = $"Deposited ${amount}";

            try
            {
                database.UpdateBalanceAndSaveTransaction(
                    user.Username,
                    newBalance,
                    description
                );
            }
            catch (SqliteException)
            {
                Console.WriteLine("Deposit failed due to a database error.");
                return;
            }

            user.Balance = newBalance;

            Console.WriteLine("Deposit successful.");
            Console.WriteLine("Updated balance: $" + user.Balance);
        }

        // Allows the logged-in user to withdraw money if sufficient funds are available
        public void Withdraw(User user)
        {
            Console.Write("\nEnter amount to withdraw: ");
            string input = Console.ReadLine() ?? "";
            decimal amount;

            while (!decimal.TryParse(input, out amount))
            {
                Console.WriteLine("Only numerical data to be entered for withdrawal.");
                Console.Write("Enter amount to withdraw: ");
                input = Console.ReadLine() ?? "";
            }

            if (!AmountValidator.IsValidAmount(amount))
            {
                Console.WriteLine("Withdrawal amount must be greater than zero.");
                return;
            }

            if (!WithdrawalValidator.CanWithdraw(user.Balance, amount))
            {
                Console.WriteLine("Not sufficient fund available.");

                string failedDescription =
                    $"Failed withdrawal of {amount.ToString("F2", CultureInfo.InvariantCulture)} (insufficient funds)";

                try
                {
                    database.SaveTransaction(user.Username, failedDescription);
                }
                catch (SqliteException)
                {
                    Console.WriteLine(
                        "Unable to record failed withdrawal due to a database error.");
                    return;
                }

                user.Transactions.Add(failedDescription);

                return;
            }

            if (!BalanceCalculator.TryCalculateWithdrawal(
                user.Balance, amount, out decimal newBalance))
            {
                Console.WriteLine(
                    "Unable to process withdrawal. Please check the amount and try again.");
                return;
            }

            string description =
            $"Withdrew {amount.ToString("F2", CultureInfo.InvariantCulture)}";

            try
            {
                database.UpdateBalanceAndSaveTransaction(
                    user.Username,
                    newBalance,
                    description
                );
            }
            catch (SqliteException)
            {
                Console.WriteLine("Withdrawal failed due to a database error.");
                return;
            }

            user.Balance = newBalance;
            user.Transactions.Add(description);


            Console.WriteLine("Withdrawal successful.");
            Console.WriteLine("Updated balance: $" + user.Balance);
        }

        // Allows login attempts while enforcing account-specific lockouts
        public void StartLogin()
        {
            while (true)
            {
                Console.Write("Enter username (or type 0 to go back): ");
                string username = Console.ReadLine() ?? "";

                if (username == "0")
                    return;

                while (string.IsNullOrWhiteSpace(username))
                {
                    Console.WriteLine("Username cannot be empty. Please try again.");
                    Console.Write("Enter username: ");
                    username = Console.ReadLine() ?? "";
                }

                Console.Write("Enter password: ");
                string password = Console.ReadLine() ?? "";

                while (string.IsNullOrWhiteSpace(password))
                {
                    Console.WriteLine("Password cannot be empty. Please try again.");
                    Console.Write("Enter password: ");
                    password = Console.ReadLine() ?? "";
                }

                User? loggedInUser = authenticationService.Login(
                    username, password);

                if (loggedInUser != null)
                {
                    Console.WriteLine("\nLogin successful.");
                    Console.WriteLine("Welcome to the bank system.");

                    BankingMenu(loggedInUser);
                    return;
                }

                Console.WriteLine(
                    "\nInvalid username or password, or account temporarily locked.");
            }
        }

        // Collects user details, validates them, and stores the new user
        public void SignUp()
        {
            Console.WriteLine("\n==================================");
            Console.WriteLine("             SIGN UP");
            Console.WriteLine("==================================");

            Console.Write("Enter Username: ");
            string username = Console.ReadLine() ?? "";

            while (string.IsNullOrWhiteSpace(username))
            {
                Console.WriteLine("Username cannot be empty. Please enter all details correctly.");
                Console.Write("Enter Username: ");
                username = Console.ReadLine() ?? "";
            }

            while (UsernameExists(username))
            {
                Console.WriteLine("That username already exists. Please choose a different username.");
                Console.Write("Enter Username: ");
                username = Console.ReadLine() ?? "";
            }

            Console.Write("Enter Email: ");
            string email = Console.ReadLine() ?? "";

            while (true)
            {
                if (string.IsNullOrWhiteSpace(email) ||
                    !System.Net.Mail.MailAddress.TryCreate(email, out var parsedEmail) ||
                    parsedEmail.Address != email)
                {
                    Console.WriteLine("Invalid email format. Please enter a valid email address.");
                }
                else if (EmailExists(email))
                {
                    Console.WriteLine("That email is already registered. Please use a different email address.");
                }
                else
                {
                    break;
                }

                Console.Write("Enter Email: ");
                email = Console.ReadLine() ?? "";
            }


            Console.Write("Enter Age: ");
            string? ageInput = Console.ReadLine();

            if (ageInput == null)
                return;

            int age;

            while (!int.TryParse(ageInput, out age) || age < 18 || age > 120)
            {
                Console.WriteLine("Invalid age. Age must be between 18 and 120.");
                Console.Write("Enter Age: ");

                ageInput = Console.ReadLine();

                if (ageInput == null)
                    return;
            }

            Console.Write("Enter Phone (10 digits): ");
            string phone = Console.ReadLine() ?? "";

            while (string.IsNullOrWhiteSpace(phone) || phone.Length != 10 || !IsDigitsOnly(phone))
            {
                Console.WriteLine("Phone number must be exactly 10 digits.");
                Console.Write("Enter Phone (10 digits): ");
                phone = Console.ReadLine() ?? "";
            }

            Console.Write("Enter Password (minimum 12 characters): ");
            string password = Console.ReadLine() ?? "";

            while (string.IsNullOrWhiteSpace(password) ||
                   password.Length < 12 ||
                   !password.Any(char.IsUpper) ||
                   !password.Any(char.IsLower) ||
                   !password.Any(char.IsDigit) ||
                   !password.Any(c => !char.IsLetterOrDigit(c)))
            {
                Console.WriteLine(
                    "Password must be at least 12 characters and include:");
                Console.WriteLine("- One uppercase letter");
                Console.WriteLine("- One lowercase letter");
                Console.WriteLine("- One number");
                Console.WriteLine("- One special character");

                Console.Write("Enter Password: ");
                password = Console.ReadLine() ?? "";
            }

            string passwordHash = new PasswordService().HashPassword(password);

            User newUser = new User(username, email, age, phone, passwordHash);

            database.SaveUser(
                newUser.Username,
                newUser.Email,
                newUser.Age,
                newUser.Phone,
                newUser.PasswordHash,
                newUser.Balance
            );

            users.Add(newUser);

            Console.WriteLine("\nAccount created successfully.");
            Console.WriteLine("You can now log in using your new username and password.");
        }

        // Displays banking options after successful login
        public void BankingMenu(User loggedInUser)
        {
            bool banking = true;

            while (banking)
            {
                Console.WriteLine("\n==================================");
                Console.WriteLine("          BANKING MENU");
                Console.WriteLine("==================================");
                Console.WriteLine("1. Deposit");
                Console.WriteLine("2. Withdraw");
                Console.WriteLine("3. View Balance");
                Console.WriteLine("4. View Transaction History");
                Console.WriteLine("5. Logout");

                Console.Write("Choose an option: ");

                string choice = Console.ReadLine() ?? "";

                switch (choice)
                {
                    case "1":
                        Deposit(loggedInUser);
                        break;

                    case "2":
                        Withdraw(loggedInUser);
                        break;

                    case "3":
                        ViewBalance(loggedInUser);
                        break;


                    case "4":
                        ViewTransactionHistory(loggedInUser);
                        break;


                    case "5":
                        banking = false;
                        Console.WriteLine("Logged out successfully.");
                        break;

                    default:
                        Console.WriteLine("Invalid option. Please choose 1, 2, 3, or 4.");
                        break;
                }
            }
        }

        // Displays the current balance of the logged-in user
        public void ViewBalance(User user)
        {
            Console.WriteLine("\n==================================");
            Console.WriteLine("            BALANCE");
            Console.WriteLine("==================================");
            Console.WriteLine("Current balance: $" + user.Balance);
        }

        // Displays all users currently stored in the system
        public void ViewRegisteredUsers()
        {
            Console.WriteLine("\n==================================");
            Console.WriteLine("        REGISTERED USERS");
            Console.WriteLine("==================================");

            for (int i = 0; i < users.Count; i++)
            {
                Console.WriteLine($"User {i + 1}");
                Console.WriteLine($"Username: {users[i].Username}");
                Console.WriteLine($"Email: {users[i].Email}");
                Console.WriteLine($"Age: {users[i].Age}");
                Console.WriteLine($"Phone: {users[i].Phone}");
                Console.WriteLine("----------------------------------");
            }
        }

        // Checks whether a username already exists
        private bool UsernameExists(string username)
        {
            foreach (User user in users)
            {
                if (user.Username.Equals(username, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // Checks whether an email already exists
        private bool EmailExists(string email)
        {
            foreach (User user in users)
            {
                if (user.Email.Equals(
                    email, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        // Checks whether the phone input contains numbers only
        private bool IsDigitsOnly(string text)
        {
            foreach (char c in text)
            {
                if (!char.IsDigit(c))
                {
                    return false;
                }
            }

            return true;
        }

        // Displays all transactions for the logged-in user
        public void ViewTransactionHistory(User user)
        {
            user.Transactions.Clear();
            user.Transactions.AddRange(
                database.LoadTransactions(user.Username));
            Console.WriteLine("\n==================================");
            Console.WriteLine("      TRANSACTION HISTORY");
            Console.WriteLine("==================================");

            if (user.Transactions.Count == 0)
            {
                Console.WriteLine("No transactions yet.");
                return;
            }

            for (int i = 0; i < user.Transactions.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {user.Transactions[i]}");
            }
        }
    }
}
