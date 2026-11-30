using System.Linq.Expressions;
using Application.Entities;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Infrastructure.Data;

// Keeps existing participation queries/API compatible while all personal columns live in guests.
// Rewrite before EF translation, so filtering, sorting and paging continue to run in PostgreSQL.
public sealed class GuestProfileQueryInterceptor : IQueryExpressionInterceptor
{
    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
        => new ProfileMembers().Visit(queryExpression);
    private sealed class ProfileMembers : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Member.DeclaringType == typeof(Guest) && node.Expression is not null
                && node.Member.Name is nameof(Guest.Name) or nameof(Guest.Email) or nameof(Guest.Phone) or nameof(Guest.ConsentAcceptedAt) or nameof(Guest.ConsentDocumentId))
                return Expression.Property(Expression.Property(Visit(node.Expression), nameof(Guest.Person)), node.Member.Name);
            return base.VisitMember(node);
        }
    }
}
