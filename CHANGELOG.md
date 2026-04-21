# CHANGELOG

## Implemented Functionality
- Implemented all types of messages both in UDP and TCP client
- UDP client successfuly resolves packet loss and packet duplication
- Graceful termination both in UDP and TCP
- Argument Parsing
- Data validation
- TCP client can resolve mutiple messages in one packet, it also resolves data fragmentation

## Known Issues
- Sending next message into server before the previous was processed can lead into undefined state
- Client is not truncating messages over 60k characters
