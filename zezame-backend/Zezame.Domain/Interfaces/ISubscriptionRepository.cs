using Zezame.Domain.Entities;

namespace Zezame.Domain.Interfaces {
    public interface ISubscriptionRepository : IRepository<Subscription> {
        /// <summary>Suscripción de la organización con su plan (con tracking).</summary>
        Task<Subscription?> GetByOrganizationAsync(Guid organizationId);
    }

    public interface IPlanRepository : IRepository<Plan> {
        Task<Plan?> GetByCodeAsync(string code);
        /// <summary>Planes contratables, ordenados para mostrar.</summary>
        Task<List<Plan>> GetActiveAsync();
    }
}
