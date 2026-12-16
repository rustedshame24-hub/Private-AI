# Private AI Assistant – Project Development Plan

## 1. Project Overview

Build a self-hosted, private AI assistant that runs using local AI models and accesses private knowledge sources without sending confidential information to public AI services.

The application should eventually become an internal AI assistant for software development, documentation, troubleshooting, and knowledge management.

### Main Objectives

- Run AI models locally.
- Keep confidential data within controlled infrastructure.
- Provide a conversational AI interface.
- Support Retrieval-Augmented Generation (RAG).
- Index and understand software repositories.
- Answer questions based on internal documentation and source code.
- Assist developers with debugging and unit testing.

## 2. Technology Stack

Use the following technologies:

### Backend
- .NET 10 Web API (LTS; changed from .NET 8, whose support ended Nov 2026 — see docs/adr/0003-dotnet-10.md)
- C#
- Entity Framework Core
- REST API

### Frontend
- Next.js
- React
- TypeScript
- Modern responsive UI

### AI Infrastructure
- Ollama
- Llama model (select an appropriate model based on available hardware)
- Local embedding model

### Data Infrastructure
- PostgreSQL
- Qdrant Vector Database

### Deployment
- Docker
- Docker Compose

All AI inference and embedding operations should run locally by default.

Do not introduce external AI APIs without explicit approval.

## 3. System Architecture

The expected architecture:

```text
User
  |
  v
Next.js Frontend
  |
  v
.NET 10 Web API
  |
  +---- AI Orchestration Service
  |         |
  |         v
  |       Ollama
  |         |
  |         v
  |       Local LLM
  |
  +---- RAG Service
  |         |
  |         +---- Embedding Model
  |         |
  |         +---- Qdrant
  |
  +---- PostgreSQL
            |
            +---- Users
            +---- Chat History
            +---- Document Metadata
```

## 4. Development Phases

### Phase 1 – Infrastructure Foundation

Tasks:

1. Create the project solution structure.
2. Configure Docker Compose.
3. Install and configure Ollama.
4. Configure the initial LLM.
5. Configure the embedding model.
6. Set up PostgreSQL.
7. Set up Qdrant.
8. Verify all services can communicate locally.

Deliverables:
- Working Docker Compose configuration.
- Running Ollama instance.
- PostgreSQL database.
- Qdrant instance.
- Basic infrastructure documentation.

Acceptance Criteria:
- All services start successfully.
- The local LLM can generate a response.
- No external AI API is required.

### Phase 2 – AI Chat Application

Tasks:

1. Create .NET Web API.
2. Implement AI service abstraction.
3. Integrate Ollama chat API.
4. Implement conversation management.
5. Save chat history in PostgreSQL.
6. Create Next.js chat interface.
7. Support streaming responses if practical.

Expected API:

- POST /api/chat
- GET /api/conversations
- GET /api/conversations/{id}
- DELETE /api/conversations/{id}

Acceptance Criteria:
- User can send messages.
- AI responds using the local model.
- Conversation history is persisted.
- User can continue previous conversations.

### Phase 3 – Knowledge Base and RAG

Tasks:

1. Implement document upload.
2. Support PDF, TXT, Markdown and DOCX.
3. Extract document text.
4. Split content into meaningful chunks.
5. Generate embeddings locally.
6. Store embeddings in Qdrant.
7. Implement semantic search.
8. Retrieve relevant content before generating answers.
9. Include source references in AI responses.

Expected API:

- POST /api/knowledge/upload
- GET /api/knowledge
- DELETE /api/knowledge/{id}
- POST /api/knowledge/search

Acceptance Criteria:
- User can upload documents.
- AI can answer questions based on uploaded documents.
- Responses include document references.
- AI should acknowledge when relevant information is unavailable.

### Phase 4 – Source Code Intelligence

This is a major feature of the project.

The AI should be able to understand software repositories.

Initial focus: .NET repositories.

Tasks:

1. Allow users to register a local repository path.
2. Scan repository files.
3. Ignore binary files, build outputs and excluded directories.
4. Support C#, JSON, XML, SQL, YAML, Markdown and configuration files.
5. Extract source code metadata.
6. Index code chunks and related metadata.
7. Support incremental indexing.
8. Retrieve relevant code based on user questions.
9. Include repository file paths in responses.

Important:
- Do not index secrets, passwords, API keys or environment credentials.
- Respect .gitignore and configurable exclusion rules.
- Never execute indexed source code.
- Never modify repository files during indexing.

Acceptance Criteria:

The AI can answer questions such as:

- Explain the payment processing flow.
- Where is the refund logic implemented?
- Which service calls the external payment provider?
- Explain the relationship between these classes.
- Find possible causes of this exception.
- Which unit tests cover this functionality?

### Phase 5 – Developer Assistant

Implement developer productivity features.

Features:

1. Code explanation.
2. Debugging assistance.
3. Exception analysis.
4. Unit test suggestions.
5. Code review assistance.
6. SQL query explanation.
7. Architecture explanation.
8. Documentation generation.

Important safety requirements:

- AI suggestions must not automatically modify files.
- Code changes require explicit user approval.
- Commands must be presented for review before execution.
- No automatic deployment or production changes.
- Clearly distinguish retrieved facts from AI-generated assumptions.

### Phase 6 – Security and Production Readiness

Tasks:

1. Implement authentication.
2. Implement role-based access control.
3. Add audit logging.
4. Secure API endpoints.
5. Protect uploaded documents.
6. Configure encrypted backups.
7. Add model and resource monitoring.
8. Add retention policies.
9. Document installation and recovery procedures.

Security requirements:

- No public access by default.
- No confidential information sent to external AI providers.
- Never store secrets in source code.
- Protect database credentials.
- Restrict repository access.
- Validate file uploads.
- Treat indexed documents and source code as untrusted data.
- Prevent prompt injection from retrieved documents.

## 5. Proposed Project Structure

```text
PrivateAI/
|
+-- src/
|   |
|   +-- PrivateAI.API/
|   |
|   +-- PrivateAI.Application/
|   |
|   +-- PrivateAI.Domain/
|   |
|   +-- PrivateAI.Infrastructure/
|   |
|   +-- PrivateAI.AI/
|   |
|   +-- PrivateAI.RAG/
|   |
|   +-- PrivateAI.SourceCode/
|
+-- frontend/
|   |
|   +-- private-ai-web/
|
+-- infrastructure/
|   |
|   +-- docker-compose.yml
|   +-- ollama/
|   +-- qdrant/
|   +-- postgres/
|
+-- docs/
|
+-- scripts/
|
+-- steps/          (step-by-step guide + progress checklist)
|
+-- tests/
|
+-- PRIVATE_AI_PROJECT_PLAN.md
+-- README.md
```

## 6. Development Rules

Claude Code must follow these rules:

1. Work incrementally, one phase at a time.
2. Analyze the existing environment before implementation.
3. Explain the architecture before writing significant code.
4. Ask for approval before executing commands that modify the environment.
5. Ask for approval before installing dependencies.
6. Ask for approval before modifying or deleting existing files.
7. Never expose API keys or credentials.
8. Write unit tests for important business logic.
9. Follow SOLID principles and clean architecture.
10. Use dependency injection.
11. Keep services independently testable.
12. Document important architectural decisions.
13. Do not implement future phases prematurely.

Do not assume hardware specifications. Check available CPU, RAM, GPU and disk space before selecting AI models.

## 7. First Milestone – MVP

The first MVP should contain only:

- Local Ollama.
- One local LLM.
- .NET 10 Web API.
- Next.js frontend.
- Basic AI chat.
- PostgreSQL chat history.
- Docker Compose.

Do not implement RAG or source code indexing yet.

The first milestone is complete when a user can open the web application, send a question, receive a response from the local AI model and retrieve previous conversations.

## 8. Claude Code Initial Instructions

Start by analyzing the development environment.

Do not immediately create files or install packages.

First:

1. Inspect the operating system.
2. Check installed .NET SDK versions.
3. Check Docker availability.
4. Check available RAM and CPU.
5. Check GPU availability if applicable.
6. Check available disk space.
7. Evaluate suitable local LLM models.
8. Propose an initial architecture.
9. Present the implementation plan for Phase 1.

Wait for explicit approval before making changes.

After approval, implement Phase 1 only.

At the end of each phase, provide:

- What was implemented.
- Files created or modified.
- Dependencies added.
- Tests performed.
- Test results.
- Known limitations.
- Next recommended steps.

Do not proceed to the next phase without approval.

## 9. Long-Term Vision

The final product should become a private developer AI assistant capable of understanding multiple repositories, internal documentation, technical architecture and development workflows.

The system should provide reliable, source-grounded answers while keeping confidential information within the organization's controlled infrastructure.
