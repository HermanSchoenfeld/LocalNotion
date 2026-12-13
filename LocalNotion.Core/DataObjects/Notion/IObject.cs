// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;
using Sphere10.Framework.Communications;
using Sphere10.Framework.Web.Notion.V1;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// An object of Local Notion's model of Notion: a page, a database, a data source, a view or a block. Each is the object of the official API's
/// client (<c>Sphere10.Framework.Web.Notion.V1</c>) with what Local Notion adds to it, so it can be used wherever the client's object can.
/// </summary>
/// <remarks>
/// Stored JSON is read as the type of this model that its <c>object</c> member names, and a block further by its <c>type</c>. An object of
/// any other kind is read as an <see cref="UnknownObject"/>.
/// </remarks>
[JsonConverter(typeof(JsonSubTypeConverter), "object")]
[JsonSubType(typeof(Page), ObjectType.PageValue)]
[JsonSubType(typeof(Database), ObjectType.DatabaseValue)]
[JsonSubType(typeof(IBlock), ObjectType.BlockValue)]
[JsonFallbackSubType(typeof(UnknownObject))]
public interface IObject : V1.IObject {
}
