import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { test } from "node:test";
import openapiTS, { astToString, COMMENT_HEADER } from "openapi-typescript";

const read = (path: string) => readFile(new URL(path, import.meta.url), "utf8").then((text) => text.replaceAll("\r\n", "\n"));

// openapi.json itself is held against the API by OpenApiDocumentTests in the backend.
test("the types are the ones of the OpenAPI document (if not: npm run api-types)", async () => {
  const made = COMMENT_HEADER + astToString(await openapiTS(JSON.parse(await read("../../openapi.json"))));
  assert.ok((await read("./api-schema.ts")) === made.replaceAll("\r\n", "\n"), "api-schema.ts is behind openapi.json: npm run api-types");
});
