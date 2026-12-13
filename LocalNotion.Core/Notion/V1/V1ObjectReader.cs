// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.Core;

/// <summary>
/// Reads an object of the official API's client library as the same object of Local Notion's model. A type of the model inherits the
/// type of that library and reads the same JSON, but an object that the library made is not one of the model, so it is written as
/// JSON by the one and read from it by the other.
/// </summary>
internal static class V1ObjectReader {
	private static readonly JsonSerializer _serializer = JsonSerializer.Create(new JsonSerializerSettings());

	/// <summary>Reads an object of the client library as a type of the model.</summary>
	/// <typeparam name="T">The type of the model that the object's JSON describes.</typeparam>
	/// <param name="source">The object of the client library, or null.</param>
	public static T Read<T>(object source)
		=> source is null ? default : JToken.FromObject(source, _serializer).ToObject<T>(_serializer);

	/// <summary>Reads an object of the client library as the page, database, data source or block that it is.</summary>
	/// <param name="source">The object of the client library, or null.</param>
	public static IObject ReadObject(V1.IObject source)
		=> source switch {
			null => null,
			V1.Page => Read<Page>(source),
			V1.Database => Read<Database>(source),
			V1.DataSource => Read<DataSource>(source),
			V1.IBlock => Read<IBlock>(source),
			_ => Read<IObject>(source)
		};
}
