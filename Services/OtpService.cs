using System.Security.Cryptography;
using System.Text;

namespace HomeEase.Services;

public interface IOtpService
{
    string Generate();
    string Hash(string otp);
    bool FixedTimeEquals(string otpHash, string suppliedOtpHash);
}

public class OtpService : IOtpService
{
    public string Generate()
    {
        return RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
    }

    public string Hash(string otp)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(otp)));
    }

    public bool FixedTimeEquals(string otpHash, string suppliedOtpHash)
    {
        var actual = Convert.FromHexString(otpHash);
        var supplied = Convert.FromHexString(suppliedOtpHash);
        return CryptographicOperations.FixedTimeEquals(actual, supplied);
    }
}
