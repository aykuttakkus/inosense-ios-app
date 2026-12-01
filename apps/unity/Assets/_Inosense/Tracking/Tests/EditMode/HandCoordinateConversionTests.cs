using NUnit.Framework;
using UnityEngine;

public class HandCoordinateConversionTests
{
    [Test]
    public void ApplyLegacyTransform_Center_ReturnsOrigin()
    {
        Vector3 r = WorldHandDisplaySpace.ApplyLegacyTransform(new Vector3(0.5f, 0.5f, 0f));
        Assert.That(r.x, Is.EqualTo(0f).Within(0.00001f));
        Assert.That(r.y, Is.EqualTo(0f).Within(0.00001f));
        Assert.That(r.z, Is.EqualTo(0f).Within(0.00001f));
    }

    [Test]
    public void ApplyLegacyTransform_Corner1_ReturnsExpected()
    {
        Vector3 r = WorldHandDisplaySpace.ApplyLegacyTransform(new Vector3(1.0f, 0.0f, -0.5f));
        Assert.That(r.x, Is.EqualTo(5.0f).Within(0.00001f));
        Assert.That(r.y, Is.EqualTo(5.0f).Within(0.00001f));
        Assert.That(r.z, Is.EqualTo(0.75f).Within(0.00001f));
    }

    [Test]
    public void ApplyLegacyTransform_Corner2_ReturnsExpected()
    {
        Vector3 r = WorldHandDisplaySpace.ApplyLegacyTransform(new Vector3(0.0f, 1.0f, 0.0f));
        Assert.That(r.x, Is.EqualTo(-5.0f).Within(0.00001f));
        Assert.That(r.y, Is.EqualTo(-5.0f).Within(0.00001f));
        Assert.That(r.z, Is.EqualTo(0.0f).Within(0.00001f));
    }
}
