using System.Diagnostics.CodeAnalysis;

using Authzed.Api.V1;
using FSH.Modules.Authorization.Contracts;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;

namespace FSH.Modules.Authorization.Infrastructure;

public static class AuthzedChannelFactory
{
    public static GrpcChannel Get(SpiceDbOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        CallCredentials callCredentials = CallCredentials.FromInterceptor((_, metadata) =>
        {
            metadata.Add("Authorization", $"Bearer {options.PresharedKey}");
            return Task.CompletedTask;
        });
        ChannelCredentials channelCredentials = options.UseTls
            ? ChannelCredentials.Create(new SslCredentials(), callCredentials)
            : ChannelCredentials.Create(ChannelCredentials.Insecure, callCredentials);
        return GrpcChannel.ForAddress(options.Endpoint, new GrpcChannelOptions
        {
            Credentials = channelCredentials,
            UnsafeUseInsecureChannelCallCredentials = !options.UseTls,
        });
    }

    [SuppressMessage("Naming", "CA1720:Identifiers should not contain type names", Justification = "Object is the SpiceDB API domain term.")]
    public static ObjectReference Object(AuthorizationObject value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ObjectReference
        {
            ObjectType = value.Definition,
            ObjectId = value.ObjectId,
        };
    }

    public static SubjectReference Subject(AuthorizationSubject value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new SubjectReference
        {
            Object = Object(value.Object),
            OptionalRelation = value.OptionalRelation is null
                ? string.Empty
                : AuthorizationSchema.Relation(value.OptionalRelation.Value),
        };
    }

    public static Consistency Consistency(AuthorizationConsistency? value) =>
        value?.AtLeastAsFreshToken is AuthorizationToken token
            ? new Consistency { AtLeastAsFresh = new ZedToken { Token = token.Value } }
            : new Consistency { MinimizeLatency = true };

    public static RelationshipUpdate Update(RelationshipMutation mutation)
    {
        ArgumentNullException.ThrowIfNull(mutation);
        var relationship = new Relationship
        {
            Resource = Object(mutation.Resource),
            Relation = AuthorizationSchema.Relation(mutation.Relation),
            Subject = Subject(mutation.Subject),
        };
        if (mutation.ExpiresAt is DateTimeOffset expiresAt)
        {
            relationship.OptionalExpiresAt = Timestamp.FromDateTimeOffset(expiresAt);
        }

        return new RelationshipUpdate
        {
            Operation = mutation.Operation == RelationshipOperation.Touch
                ? RelationshipUpdate.Types.Operation.Touch
                : RelationshipUpdate.Types.Operation.Delete,
            Relationship = relationship,
        };
    }
}
