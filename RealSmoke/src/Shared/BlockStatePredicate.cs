using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using Vintagestory.GameContent;

namespace RealSmoke;

public static class BlockStatePredicate
{
    private const string TorchHolderFilled = "Filled";

    public static Func<bool> Create(object target, string attribute)
    {
        if (string.IsNullOrEmpty(attribute)) return static () => true;

        // A torch holder's contents live in its block variant, not in any member of its entity.
        if (target is BlockEntityTorchHolder torchHolder && attribute == TorchHolderFilled)
        {
            return () => torchHolder.Block is BlockTorchHolder holder && !holder.Empty;
        }

        return ReflectionHelper.CreateGetter<bool>(target, attribute);
    }
}

public static class ReflectionHelper
{
    private const BindingFlags MemberFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly ConcurrentDictionary<(Type Target, string Member, Type Value), Delegate> OpenGettersByMember =
        new ConcurrentDictionary<(Type, string, Type), Delegate>();

    public static Func<T> CreateGetter<T>(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;

        Func<object, T> openGetter = (Func<object, T>)OpenGettersByMember.GetOrAdd(
            (target.GetType(), name, typeof(T)), key => CompileOpenGetter<T>(key.Target, key.Member));
        return openGetter == null ? null : () => openGetter(target);
    }

    public static Func<float> CreateNumberGetter(object target, string name)
    {
        Func<float> floatGetter = CreateGetter<float>(target, name);
        if (floatGetter != null) return floatGetter;

        Func<int> intGetter = CreateGetter<int>(target, name);
        return intGetter == null ? null : () => intGetter();
    }

    public static TGetter FirstGetter<TGetter>(IEnumerable<object> targets, Func<object, TGetter> createGetter)
        where TGetter : Delegate
    {
        foreach (object target in targets)
        {
            TGetter getter = createGetter(target);
            if (getter != null) return getter;
        }

        return null;
    }

    public static MethodInfo GetMethod(object target, string name, Type[] parameterTypes)
    {
        if (target == null) return null;
        return target.GetType().GetMethod(name, MemberFlags, null, parameterTypes, null);
    }

    private static Func<object, T> CompileOpenGetter<T>(Type type, string name)
    {
        ParameterExpression untypedTarget = Expression.Parameter(typeof(object));
        Expression typedTarget = Expression.Convert(untypedTarget, type);
        Expression member = TypedMemberRead(type, name, typeof(T), typedTarget);
        return member == null ? null : Expression.Lambda<Func<object, T>>(member, untypedTarget).Compile();
    }

    private static Expression TypedMemberRead(Type type, string name, Type valueType, Expression typedTarget)
    {
        PropertyInfo property = type.GetProperty(name, MemberFlags);
        if (property?.PropertyType == valueType) return Expression.Property(typedTarget, property);

        FieldInfo field = type.GetField(name, MemberFlags);
        if (field?.FieldType == valueType) return Expression.Field(typedTarget, field);

        MethodInfo method = type.GetMethod(name, MemberFlags, null, Type.EmptyTypes, null);
        if (method?.ReturnType == valueType) return Expression.Call(typedTarget, method);

        return null;
    }
}
