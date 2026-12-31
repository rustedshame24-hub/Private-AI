# customers/

Satu folder per pelanggan, berisi semua yang berbeda antar pelanggan. Build aplikasinya sama untuk semuanya. Repo ini publik dan hanya berisi `demo`; folder pelanggan sungguhan disimpan di tempat lain.

| File | Penjelasan setiap kuncinya |
|---|---|
| `customer.json` | [Isi `customer.json`](../docs/panduan/02-connector-mcp.md#isi-customerjson) |
| `connectors/<id>.json` dengan `"type": "mcp"` (Maintenance) | [Isi file connector](../docs/panduan/02-connector-mcp.md#isi-file-connector) |
| `connectors/<id>.json` dengan `"type": "rest"` (Absensi, Karyawan) | [Connector REST](../docs/panduan/02-connector-mcp.md#connector-rest-sistem-tanpa-server-mcp) |
| `prompts/*.md` | [Folder pelanggan](../docs/panduan/02-connector-mcp.md#folder-pelanggan) |

Token dan password tidak pernah ditulis di sini. Setelah mengubah isinya, naikkan `version` di `customer.json` lalu periksa dari root repo:

```powershell
dotnet run --project backend/src/PrivateAI.API -- check
```
