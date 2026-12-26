using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Samples.MoneyAndTime;

public static class MoneyColumns
{
    public static void HasMoney<T>(this EntityTypeBuilder<T> builder, Expression<Func<T, Money>> property, string name)
        where T : class =>
        builder.ComplexProperty(property, money =>
        {
            money.Property(m => m.Minor).HasColumnName($"{name}_minor");
            money.Property(m => m.Currency).HasColumnName($"{name}_currency").HasMaxLength(3)
                .HasConversion(currency => currency.Code, code => Currency.Of(code));
        });
}
