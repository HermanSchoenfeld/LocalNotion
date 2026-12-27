// Copyright (c) Herman Schoenfeld 2018 - Present. All rights reserved. (https://sphere10.com/products/localnotion)
// Author: Herman Schoenfeld <herman@sphere10.com>
//
// Distributed under the GPLv3 software license, see the accompanying file LICENSE 
// or visit https://github.com/HermanSchoenfeld/localnotion/blob/master/LICENSE
//
// This notice must not be removed when duplicating this file or its contents, in whole or in part.

using Sphere10.Framework.Application;
using System.Reflection;
using System.Runtime.InteropServices;

// In SDK-style projects such as this one, several assembly attributes that were historically
// defined in this file are now automatically added during build and populated with
// values defined in project properties. For details of which attributes are included
// and how to customise this process see: https://aka.ms/assembly-info-properties


// Setting ComVisible to false makes the types in this assembly not visible to COM
// components.  If you need to access a type in this assembly from COM, set the ComVisible
// attribute to true on that type.

[assembly: ComVisible(false)]

// The following GUID is for the ID of the typelib if this project is exposed to COM.

[assembly: Guid("860168e9-abe2-4e0c-ae02-e90a727746a9")]

[assembly: AssemblyTitle("Local Notion")]
[assembly: AssemblyDescription("Command-line interface for Local Notion")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Sphere 10 Software Pty Ltd")]
[assembly: AssemblyAuthor("Herman Schoenfeld <herman@sphere10.com>")]
[assembly: AssemblyProduct("Local Notion")]
[assembly: AssemblyProductDistribution(ProductDistribution.ReleaseCandidate)]
[assembly: AssemblyProductLink("www.sphere10.com/products/localnotion")]
[assembly: AssemblyProductCode("A49ECEC9-1E83-436c-B432-BBF7B26055E7")]
[assembly: AssemblyCopyright("Copyright \u00A9 Sphere 10 Software 2015 - {CurrentYear}")]
[assembly: AssemblyCompanyLink("www.sphere10.com")]
[assembly: AssemblyCompanyNumber("ABN 39 600 596 316")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Encrypts the key of the user secrets in the settings folder. The source is public, so it only keeps the key from a casual look.
[assembly: AssemblyApplicationSecret("vISuEM-tb4bR5AfsaMqxjLfjhL1YBEyHkGkiteNNWg0")]

// You can specify all the values or you can default the Build and Revision Numbers 
// by using the '*' as shown below:
// [assembly: AssemblyVersion("1.0.*")]
