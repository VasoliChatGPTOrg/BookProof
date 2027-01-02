# Use a local MCP client with BookProof Desktop

Open a book and select **Home → Connect AI**. Review the two read-only
fields and confirm. BookProof waits for one local client under the same
operating-system account. Start or reconnect the client after this step.
There is no HTTP listener and BookProof needs no vendor account, key or
subscription. Client software may have its own fees and may forward
approved text to a remote model. The displayed client name is self-reported.

Configure the MCP client to launch the **same desktop executable** with the
single argument `--mcp`. Use an absolute path. On macOS choose the binary
inside `BookProof.app/Contents/MacOS`. Quote paths containing spaces.

## Examples

[Codex](https://developers.openai.com/codex/mcp/)

```sh
codex mcp add bookproof -- "/absolute/path/to/BookProof" --mcp
```

[Claude Code](https://code.claude.com/docs/en/mcp)

```sh
claude mcp add --transport stdio bookproof -- "/absolute/path/to/BookProof" --mcp
```

For a client with an MCP server configuration file, including a
[ChatGPT Desktop plugin that supports local apps](https://developers.openai.com/plugins/deploy/desktop-only),
adapt this entry to the client and installation path. A desktop plugin
may also require a manifest and installation permissions. A client offering
only a remote server URL cannot launch this stdio command.

```json
{
  "mcpServers": {
    "bookproof": {
      "type": "stdio",
      "command": "C:\\Apps\\BookProof.exe",
      "args": ["--mcp"]
    }
  }
}
```

## Access and verification

1. List tools. Only `bookproof_book_title` and `bookproof_document_count`
   are available. Neither takes arguments. Listing tools discloses no book data.
2. Ask for the number of documents. Confirm the client and book side in
   BookProof. Denial returns an error without the value. Allowing once applies
   to this one call. The title tool only returns explicit title metadata.
3. Open **AI permissions** or **AI activity** to see the per-book limits and
   recent decisions without answers. Turning a field off blocks requests even
   when a client is connected. Hiding the whole book blocks both fields.
4. Use **Connect AI** again to disconnect. Switching books or closing the
   window retires the connection. If the client started before BookProof was
   ready, enable the connection and restart its MCP process.

A second client needs a new connection. These tools cannot edit the book,
read a selection, inspect files, or export a chapter. The desktop bridge uses
newline-delimited UTF-8 JSON-RPC with a 64 KiB message limit. It handles
requests serially. Disconnect to cancel the session.
