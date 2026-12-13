// 12-13 (QX, battle 2.0): Let the test assemblies drive internal effect hooks for frame-by-frame review.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Lingmu.Tests.PlayMode")]
[assembly: InternalsVisibleTo("Lingmu.Tests.EditMode")]
