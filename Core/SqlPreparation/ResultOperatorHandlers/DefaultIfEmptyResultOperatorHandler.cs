// This file is part of the re-linq project (relinq.codeplex.com)
// Copyright (c) rubicon IT GmbH, www.rubicon.eu
// 
// re-linq is free software; you can redistribute it and/or modify it under 
// the terms of the GNU Lesser General Public License as published by the 
// Free Software Foundation; either version 2.1 of the License, 
// or (at your option) any later version.
// 
// re-linq is distributed in the hope that it will be useful, 
// but WITHOUT ANY WARRANTY; without even the implied warranty of 
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the 
// GNU Lesser General Public License for more details.
// 
// You should have received a copy of the GNU Lesser General Public License
// along with re-linq; if not, see http://www.gnu.org/licenses.
// 

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Remotion.Linq.Clauses.ResultOperators;
using Remotion.Linq.Clauses.StreamedData;
using Remotion.Linq.SqlBackend.SqlStatementModel;
using Remotion.Linq.SqlBackend.SqlStatementModel.Resolved;
using Remotion.Linq.SqlBackend.SqlStatementModel.SqlSpecificExpressions;
using Remotion.Linq.SqlBackend.SqlStatementModel.Unresolved;
using Remotion.Utilities;

namespace Remotion.Linq.SqlBackend.SqlPreparation.ResultOperatorHandlers
{
  /// <summary>
  /// <see cref="DefaultIfEmptyResultOperatorHandler"/> handles the <see cref="DefaultIfEmptyResultOperator"/>. It wraps the SQL statement into
  /// a subquery and puts that subquery into a left join.
  /// </summary>
  public class DefaultIfEmptyResultOperatorHandler : ResultOperatorHandler<DefaultIfEmptyResultOperator>
  {
    public override void HandleResultOperator (
        DefaultIfEmptyResultOperator resultOperator,
        SqlStatementBuilder sqlStatementBuilder,
        UniqueIdentifierGenerator generator,
        ISqlPreparationStage stage,
        ISqlPreparationContext context)
    {
      ArgumentUtility.CheckNotNull (nameof(resultOperator), resultOperator);
      ArgumentUtility.CheckNotNull (nameof(sqlStatementBuilder), sqlStatementBuilder);
      ArgumentUtility.CheckNotNull (nameof(generator), generator);
      ArgumentUtility.CheckNotNull (nameof(stage), stage);
      ArgumentUtility.CheckNotNull (nameof(context), context);

      if (resultOperator.OptionalDefaultValue != null)
      {
        var message =
            "The DefaultIfEmpty operator is not supported if a default value is specified. Use the overload without a specified default value.";
        throw new NotSupportedException (message);
      }

      // TODO RMLNQSQL-77: Changed this code here back to the "correct" solution which avoids substatements by putting the WHERE condition into
      // a LEFT JOIN condition, but generates unnecessary "ON (1 = 1)" stuff when no JOIN is needed.
      // TODO RMLNQSQL-77: Idea: Do not generate "(1 = 1)" as a join condition, but make this a "NullJoinConditionExpression" instead. Then, detect
      // that expression when generating SQL and generate an OUTER APPLY instead of a LEFT JOIN. Should be the best of both worlds.

      // If there's more than one table, convert the current statement into a substatement.
      // This ensures that there is exactly one table that holds everything we want to put into a LEFT JOIN.
      // TODO RMLNQSQL-77: This is probably missing conditions. E.g., what about GroupBy?
      if (sqlStatementBuilder.SqlTables.Count != 1 || sqlStatementBuilder.SetOperationCombinedStatements.Any())
      {
        MoveCurrentStatementToSqlTable (sqlStatementBuilder, context, stage);
      }

      // Now, since there is exactly one top-level table in this statement (and no UNIONS etc.), "DefaultIfEmpty" can be implemented simply by
      // converting that table into the right part of a left join with a dummy table.
      // It's important to convert the WHERE condition into a JOIN condition, otherwise it would be applied _after_ the left join rather than
      // _during_ the left join.

      // Create a new dummy table that guarantees delivering a single row. This is important to get a "default" row if the joined table doesn't return
      // anything.
      var dummyRowTable = new SqlTable (UnresolvedDummyRowTableInfo.Instance);

      // Add the original table to the dummy table as a LEFT JOIN, use the WHERE condition as the JOIN condition (if any; otherwise use (1 = 1)):
      var originalSqlTable = sqlStatementBuilder.SqlTables[0];
      var joinCondition = sqlStatementBuilder.WhereCondition ?? Expression.Equal (new SqlLiteralExpression (1), new SqlLiteralExpression (1));
      var join = new SqlJoin (originalSqlTable.SqlTable, JoinSemantics.Left, joinCondition);
      // The right side of a join must not reference the left side of a join in SQL (apart from in the join condition). This restriction is fulfilled
      // here because the left side is just the dummyRowTable (and there is nothing else in this statement).
      // TODO RMLNQSQL-77: When optimizing "away" the containing subquery (i.e., the statement represented by sqlStatementBuilder), take extra...
      // care that this restriction is _not_ broken.
      dummyRowTable.AddJoin (@join);

      // Replace original table with dummy table:
      sqlStatementBuilder.SqlTables.Clear();
      sqlStatementBuilder.SqlTables.Add (new SqlAppendedTable(dummyRowTable, JoinSemantics.Inner));

      // WHERE condition was moved to JOIN condition => no longer needed.
      sqlStatementBuilder.WhereCondition = null;

      // Further TODOs:
      // TODO RMLNQSQL-81: In SqlContextTableInfoVisitor, replace "!=" with !Equals checks for SqlStatements. Change SqlStatement.Equals to perform a ref check first for performance.
      // TODO RMLNQSQL-81: Rename ITableInfo.GetResolvedTableInfo and IJoinInfo.GetResolvedJoinInfo to ConvertTo...
    }
  }
}