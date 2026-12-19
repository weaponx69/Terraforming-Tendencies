using GameDevTV.RTS.Units;
using NUnit.Framework;
using UnityEngine;

namespace GameDevTV.RTS.Tests
{
    public sealed class HopperVehicleMeshTests
    {
        [Test]
        public void HopperMesh_IsBuilt_WithMaterialsAndSensibleBounds()
        {
            var mesh = HopperVehicleMesh.Mesh;
            Assert.IsNotNull(mesh);
            Assert.Greater(mesh.vertexCount, 200);
            Assert.AreEqual(6, mesh.subMeshCount);
            var mats = HopperVehicleMesh.Materials;
            Assert.AreEqual(6, mats.Length);
            foreach (var m in mats) Assert.IsNotNull(m);
            Assert.Less(mesh.bounds.size.y, 7f);
            Assert.Greater(mesh.bounds.size.y, 3.5f);
            Assert.AreEqual(0f, mesh.bounds.min.y, 0.15f);
        }
    }
}