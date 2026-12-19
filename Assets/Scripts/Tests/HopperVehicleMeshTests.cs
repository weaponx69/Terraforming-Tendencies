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
            Assert.Greater(mesh.vertexCount, 800);
            Assert.AreEqual(9, mesh.subMeshCount);
            var mats = HopperVehicleMesh.Materials;
            Assert.AreEqual(9, mats.Length);
            foreach (var m in mats) Assert.IsNotNull(m);
            Assert.Less(mesh.bounds.size.y, 6.5f);
            Assert.Greater(mesh.bounds.size.y, 4.5f);
            Assert.GreaterOrEqual(mesh.bounds.min.y, -0.25f);
            Assert.AreEqual(0.06f, HopperVehicleMesh.FootPadContactY, 0.001f);
            Assert.Greater(HopperVehicleMesh.WorldPerMeter, 0.35f);
        }
    }
}