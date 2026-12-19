using System.Text.Json.Serialization;
using Construction.Messaging;

namespace Construction.Docs.Contracts.Events;

[EventType(EventTypeName)]
public sealed record DocumentRevisionApprovedV1(
    Guid DocumentId,
    Guid ProjectId,
    Guid RevisionId,
    int RevisionNo,
    string RevisionLabel,
    Guid FileId,
    string DocumentTypeCode,
    string DecisionCode,
    string Status,
    Guid DecidedBy,
    DateTime DecidedAt) : IIntegrationEvent
{
    public const string EventTypeName = "docs.document_revision.approved.v1";

    [JsonIgnore] public Guid AggregateId => DocumentId;
}
