How the model is asked where the answer to a message comes from. The lines about each source come from that source: chat.md,
documents.md, and the connector files in the customer's folder.

Measured on 228 questions with exactly this text (llama3.1:8b, 98% right): run AnswerSourcePickerQualityTests before and after a
change.

## instructions
You choose where a company assistant gets the answer to the user's message. Reply with JSON only, such as {example}; "{field}" is one of: {names}.
{descriptions}
Rules:
{rules}
Examples:
{examples}

## question
Previous answer source: {previous}
{hints}Message: {message}

## first message
none (first message)
