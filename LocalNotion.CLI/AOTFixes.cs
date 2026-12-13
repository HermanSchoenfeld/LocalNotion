// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using LocalNotion.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Sphere10.Framework.Communications;
using V1 = Sphere10.Framework.Web.Notion.V1;

namespace LocalNotion.CLI;

/// <summary>
/// Preserves what Newtonsoft.Json reaches only by reflection when it reads and writes the registry and the Notion objects, so that the
/// opt-in native build (<c>-p:LocalNotionNativeAot=true</c>) serialises them as the ordinary build does.
/// </summary>
/// <remarks>
/// The models themselves are kept whole by the project file, which roots LocalNotion.Core and Sphere10.Framework.Web.Notion under the
/// same switch.
/// The native compiler cannot check Newtonsoft.Json's reflection, so a model or converter added later has to be run in the native
/// executable. An ordinary build ignores these declarations.
/// </remarks>
internal static class AOTFixes {

	// What the command-line layer reads of a command class: its constructor and its attributed properties.
	private const DynamicallyAccessedMemberTypes CommandLineMembers =
		DynamicallyAccessedMemberTypes.PublicParameterlessConstructor | DynamicallyAccessedMemberTypes.PublicProperties;

	// A converter that is named only in a [JsonConverter] attribute is constructed from its type. Without these constructors the
	// registry cannot be written, and no Notion object with a "type" or "object" discriminator can be read. The first two are
	// always named without arguments, and JsonSubTypeConverter is named with its discriminator.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(StringEnumConverter))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(IsoDateTimeConverter))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(JsonSubTypeConverter))]
	// A [JsonExtensionData] member is created as a Dictionary and filled through the indexer of its interface, both found by name.
	// The registry and the Git settings hold JToken values there, the Notion models hold object values.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(IDictionary<string, JToken>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(Dictionary<string, JToken>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(IDictionary<string, object>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(Dictionary<string, object>))]
	// Each extensible enumeration of the official API's client, which the Notion model takes its enumerations from, is a struct that
	// names its own closed converter in an attribute.
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.BlockType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.Color>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.NumberedListFormat>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.PropertyType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.RichTextType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.RelativeDateValue>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.VerificationStatus>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.ObjectType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.PropertyValueType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.ViewType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.WebhookEventType>))]
	[DynamicDependency(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor, typeof(V1.ExtensibleEnumConverter<V1.NotionAPIErrorCode>))]
	[DynamicDependency(nameof(CreateExtensibleEnumConverters))]
	// The command line is read from the attributed properties of its classes, and each command is created from its type when the line names it.
	[DynamicDependency(CommandLineMembers, typeof(Program.LocalNotionCommandLine))]
	[DynamicDependency(CommandLineMembers, typeof(Program.StatusRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.InitRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.GitRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.ThemesCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.RedirectsCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.CMSCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.CleanRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.RemoveRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.ListContentsCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.PullRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.SyncRepositoryCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.RenderCommandArguments))]
	[DynamicDependency(CommandLineMembers, typeof(Program.PruneCommandArguments))]
	internal static void Retain() {
	}

	// Metadata alone gives the native compiler no code for a generic converter that is closed over a struct. This method constructs
	// each of them, so that their code exists. It is kept through the declaration above and never called.
	private static JsonConverter[] CreateExtensibleEnumConverters()
		=> [
			new V1.ExtensibleEnumConverter<V1.BlockType>(),
			new V1.ExtensibleEnumConverter<V1.Color>(),
			new V1.ExtensibleEnumConverter<V1.NumberedListFormat>(),
			new V1.ExtensibleEnumConverter<V1.PropertyType>(),
			new V1.ExtensibleEnumConverter<V1.RichTextType>(),
			new V1.ExtensibleEnumConverter<V1.RelativeDateValue>(),
			new V1.ExtensibleEnumConverter<V1.VerificationStatus>(),
			new V1.ExtensibleEnumConverter<V1.ObjectType>(),
			new V1.ExtensibleEnumConverter<V1.PropertyValueType>(),
			new V1.ExtensibleEnumConverter<V1.ViewType>(),
			new V1.ExtensibleEnumConverter<V1.WebhookEventType>(),
			new V1.ExtensibleEnumConverter<V1.NotionAPIErrorCode>()
		];
}
