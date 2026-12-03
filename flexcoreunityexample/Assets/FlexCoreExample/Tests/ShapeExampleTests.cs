using NUnit.Framework;
using static FlexCoreExample.ShapeExample;

namespace FlexCoreExample.Tests
{
    /// <summary>The generated union members work in a consuming assembly: conversion, kind, dispatch, ToString, size budget, expand.</summary>
    public class ShapeExampleTests
    {
        [Test]
        public void Union_Dispatches_To_The_Stored_Variant()
        {
            Shape circle = new Circle { Radius = 2 };
            Shape square = new Square { Side = 3 };

            Assert.AreEqual(Shape.Types.Circle, circle.Type);
            Assert.AreEqual(Shape.Types.Square, square.Type);
            Assert.AreEqual(3.14159f * 4, circle.Area(), 1e-4f);
            Assert.AreEqual(9f, square.Area());
            StringAssert.Contains("Square", square.ToString());
        }

        [Test]
        public void Union_Fits_Its_MaxSizeBytes()
        {
            // The conversion runs Shape's generated static constructor, whose LogError (above MaxSizeBytes) fails the test
            Shape shape = new Square { Side = 1 };

            Assert.AreEqual(16, Shape.MaxSizeBytes);
            Assert.AreEqual(Shape.Types.Square, shape.Type);
        }

        [Test]
        public void Fields_Expand_Writes_One_With_Method_Per_Field()
        {
            var circle = new Circle { Radius = 1 }.WithRadius(5);

            Assert.AreEqual(5f, circle.Radius);
        }
    }
}
