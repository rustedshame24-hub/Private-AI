// Shared by the API clients: one place that turns network failures and problem details into ApiError.

/** Status 0 means the API could not be reached at all (not running, wrong URL, CORS refused). */
export const UnreachableStatus = 0;

/** A failed API call. `code` comes from the API's problem details (Unavailable, ModelNotFound, Failed, Conflict). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string | null;
  readonly detail: string | null;
  readonly fieldErrors: Record<string, string[]>;
  /** Other fields of the problem details, e.g. fileName of the document a duplicate upload matches. */
  readonly extensions: Record<string, unknown>;

  constructor(
    status: number,
    message: string,
    code: string | null = null,
    detail: string | null = null,
    fieldErrors: Record<string, string[]> = {},
    extensions: Record<string, unknown> = {},
  ) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
    this.extensions = extensions;
  }
}

interface ProblemDetails {
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
  [extension: string]: unknown;
}

/** The request helpers both clients use, bound to one API address. */
export interface Http {
  /** Sends the request; network failures become ApiError with status 0, a cancellation is passed through. */
  send(path: string, init?: RequestInit): Promise<Response>;
  /** Like send, but a non-success status becomes an ApiError built from the problem details. */
  sendOk(path: string, init?: RequestInit): Promise<Response>;
  getJson<T>(path: string): Promise<T>;
}

export function createHttp(baseUrl: string, fetchImpl: typeof fetch = fetch): Http {
  async function send(path: string, init?: RequestInit): Promise<Response> {
    let response: Response;
    try {
      response = await fetchImpl(`${baseUrl}${path}`, init);
    } catch (error) {
      if (isAbort(error)) {
        throw error;
      }
      throw new ApiError(UnreachableStatus, "The API could not be reached.", null, failureText(error));
    }
    return response;
  }

  async function sendOk(path: string, init?: RequestInit): Promise<Response> {
    const response = await send(path, init);
    if (!response.ok) {
      throw await toApiError(response);
    }
    return response;
  }

  return {
    send,
    sendOk,
    getJson: async <T>(path: string): Promise<T> => (await (await sendOk(path)).json()) as T,
  };
}

async function toApiError(response: Response): Promise<ApiError> {
  const fallback = `HTTP ${response.status}`;
  let problem: ProblemDetails = {};
  try {
    problem = (await response.json()) as ProblemDetails;
  } catch {
    // Not JSON (e.g. a proxy error page): the status code alone still says what happened.
  }

  const { title, detail, code, errors, ...extensions } = problem;
  return new ApiError(response.status, title ?? fallback, code ?? null, detail ?? null, errors ?? {}, extensions);
}

export function isAbort(error: unknown): boolean {
  return error instanceof DOMException && error.name === "AbortError";
}

export function failureText(error: unknown): string {
  return error instanceof Error ? error.message : String(error);
}
