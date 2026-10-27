using System.Security.Cryptography;

namespace BarChip.PermissionControl.Models;

/// <summary>
/// 保存用户密码的哈希与随机盐，不持久化明文密码。
/// </summary>
/// <param name="Hash">密码哈希文本。</param>
/// <param name="Salt">密码哈希使用的随机盐。</param>
public sealed record PasswordCredential(string Hash, string Salt)
{
   private const int SaltSize = 16;
   private const int KeySize = 32;
   private const int Iterations = 100_000;

   /// <summary>
   /// 为输入密码生成随机盐和哈希凭据。
   /// </summary>
   /// <param name="password">密码。</param>
   /// <returns>包含哈希和随机盐的密码凭据。</returns>
   public static PasswordCredential Create(string password)
   {
      EnsurePassword(password);

      var salt = RandomNumberGenerator.GetBytes(SaltSize);
      var hash = HashPassword(password, salt);
      return new PasswordCredential(
         Convert.ToBase64String(hash),
         Convert.ToBase64String(salt));
   }

   /// <summary>
   /// 验证输入密码是否与保存的凭据匹配。
   /// </summary>
   /// <param name="password">密码。</param>
   /// <returns>输入密码是否与保存的凭据匹配。</returns>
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

   /// <summary>
   /// 使用随机盐计算密码哈希。
   /// </summary>
   /// <param name="password">密码。</param>
   /// <param name="salt">密码哈希使用的随机盐。</param>
   /// <returns>使用给定随机盐计算的密码哈希字节。</returns>
   private static byte[] HashPassword(string password, byte[] salt)
   {
      using var pbkdf2 = new Rfc2898DeriveBytes(
         password,
         salt,
         Iterations,
         HashAlgorithmName.SHA256);
      return pbkdf2.GetBytes(KeySize);
   }

   /// <summary>
   /// 检查密码是否符合凭据创建要求。
   /// </summary>
   /// <param name="password">密码。</param>
   private static void EnsurePassword(string password)
   {
      if (string.IsNullOrWhiteSpace(password))
         throw new ArgumentException("Password cannot be null, empty, or whitespace.", nameof(password));
   }
}
