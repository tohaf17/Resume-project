import Link from 'next/link';
import { Badge, Button, Card, CardContent, CardDescription, CardFooter, CardHeader, CardTitle, EmptyState } from '@/components/UI';
import type { TariffPlanResponse } from '@/lib/api/types';
import { PlanActionButton } from './PlanActionButton';

export interface PricingPlansProps {
    plans: TariffPlanResponse[];
}

export function PricingPlans({ plans }: PricingPlansProps) {
    if (plans.length === 0) {
        return (
            <EmptyState
                title="Тарифні плани зараз оновлюються"
                description="Ви вже можете безкоштовно створити резюме з відкритих шаблонів."
                action={
                    <Link href="/templates">
                        <Button>Перейти до шаблонів</Button>
                    </Link>
                }
            />
        );
    }

    return (
        <div
            className={
                plans.length === 1
                    ? 'mx-auto grid max-w-md grid-cols-1 gap-6'
                    : 'grid grid-cols-1 gap-6 md:grid-cols-2 lg:grid-cols-3'
            }
        >
            {plans.map((plan) => {
                const isFree = plan.price <= 0;
                return (
                    <Card key={plan.id} className="flex flex-col justify-between">
                        <div>
                            <CardHeader>
                                <div className="flex items-center justify-between gap-2">
                                    <CardTitle className="text-xl">{plan.name}</CardTitle>
                                    <Badge variant={isFree ? 'success' : 'primary'}>
                                        {isFree ? 'Безкоштовно' : 'Pro'}
                                    </Badge>
                                </div>
                                <CardDescription>
                                    {plan.durationDays > 0
                                        ? `Термін дії: ${plan.durationDays} днів`
                                        : 'Без обмеження терміну'}
                                </CardDescription>
                            </CardHeader>

                            <div className="my-4 flex items-baseline gap-1">
                                <span className="text-3xl font-bold text-text">
                                    {isFree ? 'Безкоштовно' : plan.price}
                                </span>
                                {!isFree && (
                                    <span className="text-sm text-text-muted">{plan.currency}</span>
                                )}
                            </div>

                            <CardContent>
                                <ul className="flex flex-col gap-2.5 text-sm">
                                    {plan.features.map((feat) => (
                                        <li key={feat.id} className="flex items-start gap-2">
                                            <span className="mt-0.5 font-bold text-success" aria-hidden="true">
                                                ✓
                                            </span>
                                            <span>{feat.name}</span>
                                        </li>
                                    ))}
                                </ul>
                            </CardContent>
                        </div>

                        <CardFooter>
                            <PlanActionButton isFree={isFree} />
                        </CardFooter>
                    </Card>
                );
            })}
        </div>
    );
}
