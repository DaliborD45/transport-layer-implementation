/**
 * @file ErrorCodes.cs
 * @brief Enum that defines error codes for the application
 * @author Dalibor Detko
 */
namespace ErrorCodesNamespace {
  public enum ErrorCodes
  {
      OK = 0,
      NoValidIpAddressFound = 1,
      ErrorDuringPacketScanning = 2, 
      WrongParsingArgument = 3
  }
}
