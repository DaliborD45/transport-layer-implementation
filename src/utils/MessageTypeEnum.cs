/**
 * @file DataValidator.cs
 * @brief Enum that defines message types for the application
 * @author Dalibor Detko
 */
enum MessageTypeEnum
{
    CONFIRM = 0x00, 
    REPLY = 0x01,
    AUTH = 0x02,
    JOIN = 0x03,
    MSG = 0x04,
    PING = 0xFD, //only UDP, only server sends it to client
    ERROR = 0xFE,
    BYE = 0xFF,
}
