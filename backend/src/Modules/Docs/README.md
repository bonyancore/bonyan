# Docs module

- Module code: `docs`
- Database schema: `docs`
- Product scope: [Documents, Quality and Safety](https://app.notion.com/p/02a31d37377982949e9001a39485807c)
- Ticket scope implemented here: DOC-401 and DOC-402
- Tests: `backend/tests/Modules/Docs/Docs.Domain.Tests`

## Scope

- DOC-401 stores document metadata, the first file revision, and polymorphic links to records in other modules.
- File ownership and scan state are checked through Platform's `IFileEvidenceGateway`; file-to-record links use `IFileService`.
- DOC-402 adds numbered revisions, change notes, review decisions A/B/C/D, and approved/superseded states.
- A new approved revision becomes current and supersedes the previously approved revision. No document-number series is allocated by these tickets.
- Documents and their child rows are tenant-scoped and protected with forced row-level security.

## HTTP API

- `POST /api/v1/docs/documents` registers document metadata and its initial revision.
- `GET /api/v1/docs/documents` lists documents visible in the active tenant's accessible projects.
- `GET /api/v1/docs/documents/{id}` returns one document with revisions and record links.
- `POST /api/v1/docs/documents/{id}/revisions` adds a file revision.
- `POST /api/v1/docs/documents/{id}/revisions/{revisionId}/decision` records a revision decision.

Each endpoint requires a Docs permission and carries the `docs` module code. Project membership and file scan state are checked through Platform contracts.
