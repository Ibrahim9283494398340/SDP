using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace OxuMen.Services;

// Azerbaijani text for validation messages that the framework would
// otherwise write in English ("The X field is required." and so on).
// {0} is the field's label from [Display(Name = ...)].
public class AzValidationMetadataProvider : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var attribute in context.ValidationMetadata.ValidatorMetadata
                     .OfType<ValidationAttribute>())
        {
            if (!string.IsNullOrEmpty(attribute.ErrorMessage) ||
                attribute.ErrorMessageResourceName is not null)
            {
                continue;
            }

            var message = attribute switch
            {
                RequiredAttribute => "{0} xanası doldurulmalıdır.",
                StringLengthAttribute { MinimumLength: > 0 } =>
                    "{0} ən azı {2}, ən çoxu {1} simvol olmalıdır.",
                StringLengthAttribute => "{0} ən çoxu {1} simvol ola bilər.",
                MaxLengthAttribute => "{0} ən çoxu {1} simvol ola bilər.",
                RangeAttribute range when IsOpenEnded(range) =>
                    "{0} ən azı {1} olmalıdır.",
                RangeAttribute => "{0} {1} ilə {2} arasında olmalıdır.",
                CompareAttribute => "{0} və {1} eyni deyil.",
                RegularExpressionAttribute => "{0} düzgün formatda deyil.",
                EmailAddressAttribute => "{0} düzgün e-poçt ünvanı deyil.",
                EnumDataTypeAttribute => "{0} üçün yanlış seçim.",
                _ => null
            };

            if (message is not null)
            {
                attribute.ErrorMessage = message;
            }
        }
    }

    // [Range(0, int.MaxValue)]: say "at least 0", not "0 to 2147483647".
    private static bool IsOpenEnded(RangeAttribute range) =>
        range.Maximum is int max && max == int.MaxValue;
}

public static class AzModelBindingMessages
{
    public static void Apply(MvcOptions options)
    {
        var messages = options.ModelBindingMessageProvider;

        messages.SetAttemptedValueIsInvalidAccessor(
            (value, field) => $"'{value}' dəyəri {field} üçün yanlışdır.");
        messages.SetMissingBindRequiredValueAccessor(
            field => $"{field} üçün dəyər daxil edilməyib.");
        messages.SetMissingKeyOrValueAccessor(
            () => "Dəyər tələb olunur.");
        messages.SetMissingRequestBodyRequiredValueAccessor(
            () => "Sorğunun məzmunu boşdur.");
        messages.SetNonPropertyAttemptedValueIsInvalidAccessor(
            value => $"'{value}' dəyəri yanlışdır.");
        messages.SetNonPropertyUnknownValueIsInvalidAccessor(
            () => "Daxil edilən dəyər yanlışdır.");
        messages.SetNonPropertyValueMustBeANumberAccessor(
            () => "Bu xanaya rəqəm yazılmalıdır.");
        messages.SetUnknownValueIsInvalidAccessor(
            field => $"{field} üçün daxil edilən dəyər yanlışdır.");
        messages.SetValueIsInvalidAccessor(
            value => $"'{value}' dəyəri yanlışdır.");
        messages.SetValueMustBeANumberAccessor(
            field => $"{field} rəqəm olmalıdır.");
        messages.SetValueMustNotBeNullAccessor(
            value => "Bu xana boş ola bilməz.");
    }
}
