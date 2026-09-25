using System;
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

    public static Func<T> CreateGetter<T>(object target, string name)
    {
        if (target == null || string.IsNullOrEmpty(name)) return null;
        Type type = target.GetType();

        PropertyInfo property = type.GetProperty(name, MemberFlags);
        if (property?.PropertyType == typeof(T))
            return () => (T)property.GetValue(target);

        FieldInfo field = type.GetField(name, MemberFlags);
        if (field?.FieldType == typeof(T))
            return () => (T)field.GetValue(target);

        MethodInfo method = type.GetMethod(name, MemberFlags, null, Type.EmptyTypes, null);
        if (method?.ReturnType == typeof(T))
            return () => (T)method.Invoke(target, null);

        return null;
    }

    public static MethodInfo GetMethod(object target, string name, Type[] parameterTypes)
    {
        if (target == null) return null;
        return target.GetType().GetMethod(name, MemberFlags, null, parameterTypes, null);
    }
}
