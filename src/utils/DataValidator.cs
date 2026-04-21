/**
 * @file DataValidator.cs
 * @brief Class that handles data validation for the chat client 
 * @author Dalibor Detko
 */
using System.Text.RegularExpressions;

public class DataValidator
{
    /**
     * @brief Validates input string for a valid username
     * @param input string to validate
     */
    static public bool CheckUsername(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return false;

        return Regex.IsMatch(input, @"^[a-zA-Z0-9_-]+$") && input.Length <= 20;
    }

    /**
     * @brief Validates nput string for a valid channel ID
     * @param input string to validate
     */
    static public bool CheckChannelID(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return false;
        return Regex.IsMatch(input, @"^[a-zA-Z0-9_-]+$") && input.Length <= 20;
    }

    /**
     * @brief Validates input string for a valid secret
     * @param input string to validate
     */
    static public bool CheckSecret(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return false;
        return Regex.IsMatch(input, @"^[a-zA-Z0-9_-]+$") && input.Length <= 128;
    }

    /**
     * @brief Validates input string for a valid display name
     * @param input string to validate
     */
    static public bool CheckDisplayName(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return false;
        return Regex.IsMatch(input, @"^[\x21-\x7E]+$") && input.Length <= 20;
    }

    /**
     * @brief Validates input string for a valid message content
     * @param input string to validate
     */
    static public bool CheckMessageContent(string? input)
    {
        if (string.IsNullOrEmpty(input))
            return false;
        
        foreach (char c in input)
        {
            if (!(c == '\n' || (c >= '\x20' && c <= '\x7E')))
                return false;
        }
        return true && input.Length <= 60000;
    }
}
