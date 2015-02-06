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
using System.Linq.Expressions;
using Remotion.Linq.SqlBackend.SqlStatementModel;
using Remotion.Linq.SqlBackend.SqlStatementModel.Resolved;
using Remotion.Linq.SqlBackend.SqlStatementModel.Unresolved;
using Remotion.Utilities;

namespace Remotion.Linq.SqlBackend.MappingResolution
{
  /// <summary>
  /// <see cref="MappingResolutionContext"/> holds context information required during mapping resolution stage.
  /// </summary>
  public class MappingResolutionContext : IMappingResolutionContext
  {
    private readonly Dictionary<SqlEntityExpression, SqlTable> _entityMapping;
    private readonly Dictionary<SqlGroupingSelectExpression, SqlTable> _groupReferenceMapping;
    private readonly Dictionary<UnresolvedCollectionJoinTableInfo, SqlEntityExpression> _unresolvedCollectionJoinTableInfoToOriginatingEntityMapping;

    public MappingResolutionContext ()
    {
      _entityMapping = new Dictionary<SqlEntityExpression, SqlTable>();
      _groupReferenceMapping = new Dictionary<SqlGroupingSelectExpression, SqlTable>();
      _unresolvedCollectionJoinTableInfoToOriginatingEntityMapping = new Dictionary<UnresolvedCollectionJoinTableInfo, SqlEntityExpression>();
    }

    public void AddSqlEntityMapping (SqlEntityExpression entityExpression, SqlTable sqlTable)
    {
      ArgumentUtility.CheckNotNull (nameof(entityExpression), entityExpression);
      ArgumentUtility.CheckNotNull (nameof(sqlTable), sqlTable);

      _entityMapping[entityExpression] = sqlTable;
    }

    public void AddGroupReferenceMapping (SqlGroupingSelectExpression groupingSelectExpression, SqlTable sqlTable)
    {
      ArgumentUtility.CheckNotNull (nameof(groupingSelectExpression), groupingSelectExpression);
      ArgumentUtility.CheckNotNull (nameof(sqlTable), sqlTable);

      _groupReferenceMapping[groupingSelectExpression] = sqlTable;
    }

    public SqlTable GetSqlTableForEntityExpression (SqlEntityExpression entityExpression)
    {
      ArgumentUtility.CheckNotNull (nameof(entityExpression), entityExpression);

      SqlTable result;
      if (_entityMapping.TryGetValue (entityExpression, out result))
        return result;

      var message = string.Format ("No associated table found for entity '{0}'.", entityExpression);
      throw new InvalidOperationException (message);
    }

    public SqlTable GetReferencedGroupSource (SqlGroupingSelectExpression groupingSelectExpression)
    {
      ArgumentUtility.CheckNotNull (nameof(groupingSelectExpression), groupingSelectExpression);
      SqlTable result;
      if (_groupReferenceMapping.TryGetValue (groupingSelectExpression, out result))
        return result;

      var message = string.Format ("No associated table found for grouping select expression '{0}'.", groupingSelectExpression);
      throw new InvalidOperationException (message);
    }

    public SqlEntityExpression UpdateEntityAndAddMapping (SqlEntityExpression entityExpression, Type itemType, string tableAlias, string newName)
    {
      ArgumentUtility.CheckNotNull (nameof(entityExpression), entityExpression);
      ArgumentUtility.CheckNotNull (nameof(itemType), itemType);
      ArgumentUtility.CheckNotNullOrEmpty (nameof(tableAlias), tableAlias);

      var newEntityExpression = entityExpression.Update (itemType, tableAlias, newName);
      var tableForEntityExpression = GetSqlTableForEntityExpression (entityExpression);
      AddSqlEntityMapping (newEntityExpression, tableForEntityExpression);
      return newEntityExpression;
    }

    public SqlGroupingSelectExpression UpdateGroupingSelectAndAddMapping (
        SqlGroupingSelectExpression expression, Expression newKey, Expression newElement, IEnumerable<Expression> aggregations)
    {
      ArgumentUtility.CheckNotNull (nameof(expression), expression);
      ArgumentUtility.CheckNotNull (nameof(newKey), newKey);
      ArgumentUtility.CheckNotNull (nameof(newElement), newElement);
      ArgumentUtility.CheckNotNull (nameof(aggregations), aggregations);

      var newSqlGroupingSelectExpression = expression.Update (newKey, newElement, aggregations);
      SqlTable tableForGroupingSelectExpression;
      if(_groupReferenceMapping.TryGetValue(expression, out tableForGroupingSelectExpression))
        AddGroupReferenceMapping (newSqlGroupingSelectExpression, tableForGroupingSelectExpression);
      return newSqlGroupingSelectExpression;
    }

    // TODO RMLNQSQL-78: Remove, this method doesn't add any value?
    public void AddSqlTable (SqlAppendedTable appendedTable, SqlStatementBuilder sqlStatementBuilder)
    {
      ArgumentUtility.CheckNotNull (nameof(appendedTable), appendedTable);
      ArgumentUtility.CheckNotNull (nameof(sqlStatementBuilder), sqlStatementBuilder);

      sqlStatementBuilder.SqlTables.Add (appendedTable);
    }

    public Expression RemoveNamesAndUpdateMapping (Expression expression)
    {
      ArgumentUtility.CheckNotNull (nameof(expression), expression);

      while (expression is NamedExpression)
        expression = ((NamedExpression) expression).Expression;

      if (expression is SqlEntityExpression)
      {
        var sqlEntityExpression = (SqlEntityExpression) expression;
        expression = UpdateEntityAndAddMapping (sqlEntityExpression, sqlEntityExpression.Type, sqlEntityExpression.TableAlias, null);
      }

      return expression;
    }

    // This mapping is used to store the intermediate result from resolving an UnresolvedCollectionJoinTableInfo for sharing it between
    // ResolvingTableInfoVisitor and ResolvingExpressionVisitor.
    public void AddOriginatingEntityMappingForUnresolvedCollectionJoinTableInfo (
        UnresolvedCollectionJoinTableInfo unresolvedCollectionJoinTableInfo,
        SqlEntityExpression resolvedOriginatingEntity)
    {
      ArgumentUtility.CheckNotNull (nameof(unresolvedCollectionJoinTableInfo), unresolvedCollectionJoinTableInfo);
      ArgumentUtility.CheckNotNull (nameof(resolvedOriginatingEntity), resolvedOriginatingEntity);

      _unresolvedCollectionJoinTableInfoToOriginatingEntityMapping[unresolvedCollectionJoinTableInfo] = resolvedOriginatingEntity;
    }

    public SqlEntityExpression GetOriginatingEntityForUnresolvedCollectionJoinTableInfo (
        UnresolvedCollectionJoinTableInfo unresolvedCollectionJoinTableInfo)
    {
      ArgumentUtility.CheckNotNull (nameof(unresolvedCollectionJoinTableInfo), unresolvedCollectionJoinTableInfo);
      try
      {
        return _unresolvedCollectionJoinTableInfoToOriginatingEntityMapping[unresolvedCollectionJoinTableInfo];
      }
      catch (KeyNotFoundException ex)
      {
        var message = "An originating entity for the giben UnresolvedCollectionJoinTableInfo has not been registered. Make sure the "
            + "UnresolvedCollectionJoinTableInfo is resolved before the referencing UnresolvedCollectionJoinConditionExpression is.";
        throw new KeyNotFoundException (message, ex);
      }
    }
  }
}