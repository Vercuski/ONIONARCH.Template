using ONIONARCH.Application.Contracts.Dtos;
using ONIONARCH.Domain.Entities;

namespace ONIONARCH.Tests.ApplicationTests;

/// <summary>
/// Unit tests for the sample slice's DTO mappings between API payloads and
/// <see cref="SampleEntityDefinition"/>.
/// </summary>
[TestFixture]
public class SampleDtoTests
{
    /// <summary>
    /// Verifies that a create payload maps every value onto a new, unsaved entity.
    /// </summary>
    [Test]
    public void CreateSampleRequestDto_MapToDomain_Should_CopyEveryValue_AndLeaveTheKeyUnset()
    {
        var dto = new CreateSampleRequestDto("text", true, 7, 1.5m);

        var entity = dto.MapToDomain();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entity.SampleId, Is.Zero);
            Assert.That(entity.SampleString, Is.EqualTo("text"));
            Assert.That(entity.SampleBoolean, Is.True);
            Assert.That(entity.SampleInt, Is.EqualTo(7));
            Assert.That(entity.SampleDecimal, Is.EqualTo(1.5m));
        }
    }

    /// <summary>
    /// Verifies that an update payload maps its key and every value onto the entity.
    /// </summary>
    [Test]
    public void UpdateSampleRequestDto_MapToDomain_Should_CopyTheKeyAndEveryValue()
    {
        var dto = new UpdateSampleRequestDto(12, "text", true, 7, 1.5m);

        var entity = dto.MapToDomain();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entity.SampleId, Is.EqualTo(12));
            Assert.That(entity.SampleString, Is.EqualTo("text"));
            Assert.That(entity.SampleBoolean, Is.True);
            Assert.That(entity.SampleInt, Is.EqualTo(7));
            Assert.That(entity.SampleDecimal, Is.EqualTo(1.5m));
        }
    }

    /// <summary>
    /// Verifies that the outbound DTO is populated from the entity, with the key carried by
    /// <see cref="SampleDtoRecord.Id"/>.
    /// </summary>
    [Test]
    public void SampleDtoRecord_Create_Should_ProjectTheEntity()
    {
        var entity = new SampleEntityDefinition
        {
            SampleId = 3, SampleString = "text", SampleBoolean = true, SampleInt = 7, SampleDecimal = 1.5m
        };

        var dto = SampleDtoRecord.Create(entity);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dto.Id, Is.EqualTo(3));
            Assert.That(dto.DtoSampleString, Is.EqualTo("text"));
            Assert.That(dto.DtoSampleBoolean, Is.True);
            Assert.That(dto.DtoSampleInt, Is.EqualTo(7));
            Assert.That(dto.DtoSampleDecimal, Is.EqualTo(1.5m));
            // Documented current behavior: Create does not assign DtoSampleId.
            Assert.That(dto.DtoSampleId, Is.Zero);
        }
    }

    private static readonly int[] expected = new[] { 1, 2, 3 };

    //#if (HasEfCore)

    /// <summary>
    /// Verifies that the bulk-update payload exposes the keys and setter values it was built with.
    /// </summary>
    [Test]
    public void BulkUpdateSampleRequestDto_Should_ExposeItsValues()
    {
        var dto = new BulkUpdateSampleRequestDto([1, 2, 3], true, 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dto.DtoSampleIds, Is.EqualTo(expected));
            Assert.That(dto.DtoSampleBoolean, Is.True);
            Assert.That(dto.DtoSampleIntIncrement, Is.EqualTo(5));
        }
    }
//#endif
}
