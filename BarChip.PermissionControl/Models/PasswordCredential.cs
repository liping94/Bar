using System.Security.Cryptography;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// Password verification data stored for a user. The plain text password is never persisted.
/// </summary>
public sealed record PasswordCredential(string Hash, string Salt)
{
   private const int SaltSize = 16;
   private const int KeySize = 32;
   private const int Iterations = 100_000;

   public static PasswordCredential Create(string password)
   {
      EnsurePassword(password);

      var salt = RandomNumberGenerator.GetBytes(SaltSize);
      var hash = HashPassword(password, salt);
      return new PasswordCredential(
         Convert.ToBase64String(hash),
         Convert.ToBase64String(salt));
   }

   public bool Verify(string password)
   {
      if (string.IsNullOrEmpty(password) ||
          string.IsNullOrWhiteSpace(Hash) ||
          string.IsNullOrWhiteSpace(Salt))
      {
         return false;
      }

      try
      {
         var salt = Convert.FromBase64String(Salt);
         var expectedHash = Convert.FromBase64String(Hash);
         var actualHash = HashPassword(password, salt);
         return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
      }
      catch (FormatException)
      {
         return false;
      }
   }

   private static byte[] HashPassword(string password, byte[] salt)
   {
      using var pbkdf2 = new Rfc2898DeriveBytes(
         password,
         salt,
         Iterations,
         HashAlgorithmName.SHA256);
      return pbkdf2.GetBytes(KeySize);
   }

   private static void EnsurePassword(string password)
   {
      if (string.IsNullOrWhiteSpace(password))
         throw new ArgumentException("Password cannot be null, empty, or whitespace.", nameof(password));
   }
}
